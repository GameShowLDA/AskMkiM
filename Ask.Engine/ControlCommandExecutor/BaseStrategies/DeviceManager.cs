using Ask.Core.Services.Config.AppSettings;
using Ask.Core.Services.Extensions;
using Ask.Core.Shared.DTO.Devices.RelaySwitchModule;
using Ask.Core.Shared.Interfaces.DeviceInterfaces.RelaySwitchModule;
using Ask.Core.Shared.Interfaces.DeviceInterfaces.SwitchingDevice;
using Ask.Core.Shared.Interfaces.UiInterfaces;
using Ask.Core.Shared.Metadata.Enums.DeviceEnums;
using Ask.Core.Shared.Metadata.Static.Messages;
using Ask.Engine.Base.GroupMethod;
using Ask.Engine.ControlCommandAnalyser.Model;
using Ask.Engine.ControlCommandAnalyser.Model.Chains;
using Ask.Engine.ControlCommandAnalyser.Model.Interface;
using Ask.Engine.ControlCommandExecutor.Execution;

namespace Ask.Engine.ControlCommandExecutor.BaseStrategies
{
  public static class DeviceManager
  {
    /// <summary>
    /// Центральный модуль управления коммутацией реле.
    /// Объединяет менеджеры операций на уровне шин, отдельных точек, цепей и групп цепей, обеспечивая согласованное подключение, отключение и переключение между шинами A и B.
    /// Поддерживает асинхронное выполнение, реверсивную логику и обработку ошибок коммутации с участием пользователя.
    /// </summary>
    internal static class RelayModule
    {
      /// <summary>
      /// Менеджер операций коммутации на уровне шин.
      /// Обеспечивает подключение всех линий шин A и B для набора модулей коммутации реле.
      /// Используется для инициализации или восстановления общего состояния шин оборудования.
      /// </summary>
      internal static class BusManager
      {
        /// <summary>Формирует пояснение к исходным строкам команды с физическим планом из трансляции.</summary>
        internal static string FormatExplicitPointPlan(IDictionary<SwitchingBus, List<PointModel>> requests)
        {
          if (requests.Count == 0)
            return string.Empty;
          return Environment.NewLine + "  План адресации ВШ:" + Environment.NewLine +
            string.Join(Environment.NewLine, requests.Select(group => $"   {group.Key}: " +
              string.Join(", ", group.Value.Select(point =>
                $"{point.Mnemonic ?? point.ToString()} → {point}"))));
        }

        /// <summary>
        /// Проверяет все запросы ПТ/ОТ до изменения любой точки. При подключении
        /// восстанавливает только выбранную ВШ структуру, если её сбросили.
        /// </summary>
        internal static async Task ValidatePointBusOperationsAsync(
          IDictionary<SwitchingBus, List<PointModel>> requests, CommandExecutionContext context, bool prepareForConnect)
        {
          if (requests.Count == 0) return;
          var selection = context.CommandExecutionManager.RelayBuses;
          if (!selection.IsSelected &&
              context.CommandExecutionManager.CommandsToExecute.Any(command => command is VshCommandModel))
            throw new InvalidOperationException("Структура шин не задана: необходимо выполнить ВШ.");

          var modules = new List<IRelaySwitchModule>();
          foreach (var (bus, points) in requests)
            foreach (var point in points)
            {
              var module = EquipmentService.GetModuleByPoint(point)
                ?? throw new InvalidOperationException($"Модуль {point.DeviceNumber}.{point.ModuleNumber} не найден.");
              if (point.PointNumber < 1 || point.PointNumber > module.PointCount)
                throw new InvalidOperationException($"Точка {point} ({point.Mnemonic}) не существует в модуле (максимум {module.PointCount}).");
              if (bus is < SwitchingBus.A1 or > SwitchingBus.B4)
                throw new InvalidOperationException($"Некорректная отдельная шина {bus}.");
              if (selection.IsSelected)
                selection.ValidatePointBus(module, bus);
              else if (!Enum.GetValues<SwitchingBusNew>().Any(pair =>
                SupportedBusPairsExtensions.ThroughBus(module.BusType).Supports(pair) &&
                BusConverter.TrySplitAbBus(pair, out var a, out var b) && (bus == a || bus == b)))
                throw new InvalidOperationException($"Модуль {point.DeviceNumber}.{point.ModuleNumber} не поддерживает шину {bus}.");
              modules.Add(module);
            }

          if (selection.IsSelected)
          {
            if (prepareForConnect)
              await selection.EnsureAsync(modules, context.Console);
            else
              selection.ValidateCurrentStructure(modules);
          }
        }

        internal static async Task EnsureBusStructureAsync(IEnumerable<IRelaySwitchModule> relaySwitchModules, CommandExecutionContext context)
        {
          var selection = context.CommandExecutionManager.RelayBuses;
          if (selection.IsSelected)
          {
            await selection.EnsureAsync(relaySwitchModules, context.Console);
            return;
          }

          if (context.CommandExecutionManager.CommandsToExecute.Any(command => command is VshCommandModel))
            throw new InvalidOperationException("Структура шин не задана: необходимо выполнить ВШ.");

          // Прежнее поведение для автономного вызова исполнителя без модели ВШ.
          var userMessageService = context.Console;
          foreach (var module in relaySwitchModules)
          {
            BusConverter.TrySplitAbBus(module.BusType, out SwitchingBus busA, out SwitchingBus busB);
            await module.BusManager.ConnectBusAsync(busA, userMessageService: userMessageService);
            await module.BusManager.ConnectBusAsync(busB, userMessageService: userMessageService);
          }
        }
      }

      /// <summary>
      /// Менеджер операций коммутации на уровне отдельной точки.
      /// Обеспечивает подключение, отключение и переключение точки между шинами A и B через соответствующий модуль реле.
      /// Поддерживает реверсивную логику выполнения операций и взаимодействие с пользователем при ошибках коммутации.
      /// </summary>
      internal static class PointManager
      {
        /// <summary>
        /// Подключает указанную точку к шине A через соответствующий модуль коммутации.
        /// В случае неудачи предлагает пользователю повторить попытку.
        /// </summary>
        /// <param name="point">Точка, которую необходимо подключить к шине A.</param>
        /// <param name="messageService">Сервис для отображения сообщений и взаимодействия с пользователем.</param>
        /// <exception cref="RelayControlException">
        /// Выбрасывается при невозможности подключения точки после всех попыток.
        /// </exception>
        public static async Task ConnectPointToBusAAsync(PointModel point, IUserInteractionService messageService, bool revers)
        {
          if (!revers)
          {
            var module = EquipmentService.GetModuleByPoint(point);
            await module.PointManager.ConnectRelayAsync(bus: BusPoint.A, point.PointNumber, messageService);
          }
          else
          {
            await ConnectPointToBusBAsync(point, messageService, false);
          }
        }

        /// <summary>
        /// Подключает указанную точку к шине B через соответствующий модуль коммутации.
        /// В случае неудачи предлагает пользователю повторить попытку.
        /// </summary>
        /// <param name="point">Точка, которую необходимо подключить к шине B.</param>
        /// <param name="messageService">Сервис для отображения сообщений и взаимодействия с пользователем.</param>
        /// <exception cref="RelayControlException">
        /// Выбрасывается при невозможности подключения точки после всех попыток.
        /// </exception>
        public static async Task ConnectPointToBusBAsync(PointModel point, IUserInteractionService messageService, bool revers)
        {
          if (!revers)
          {
            var module = EquipmentService.GetModuleByPoint(point);
            await module.PointManager.ConnectRelayAsync(bus: BusPoint.B, point.PointNumber, messageService);
          }
          else
          {
            await ConnectPointToBusAAsync(point, messageService, false);
          }
        }

        /// <summary>
        /// Отключает указанную точку от шины A через соответствующий модуль коммутации.
        /// В случае неудачи предлагает пользователю повторить попытку.
        /// </summary>
        /// <param name="point">Точка, которую необходимо отключить от шины A.</param>
        /// <param name="messageService">Сервис для отображения сообщений и взаимодействия с пользователем.</param>
        /// <exception cref="RelayControlException">
        /// Выбрасывается при невозможности отключить точку после всех попыток.
        /// </exception>
        public static async Task DisconnectPointFromBusAAsync(PointModel point, IUserInteractionService messageService, bool revers)
        {
          if (!revers)
          {
            var module = EquipmentService.GetModuleByPoint(point);
            await module.PointManager.DisconnectRelayAsync(bus: BusPoint.A, point.PointNumber, messageService);
          }
          else
          {
            await DisconnectPointFromBusBAsync(point, messageService, false);
          }
        }

        /// <summary>
        /// Отключает указанную точку от шины B через соответствующий модуль коммутации.
        /// В случае неудачи предлагает пользователю повторить попытку.
        /// </summary>
        /// <param name="point">Точка, которую необходимо отключить от шины A.</param>
        /// <param name="messageService">Сервис для отображения сообщений и взаимодействия с пользователем.</param>
        /// <exception cref="RelayControlException">
        /// Выбрасывается при невозможности отключить точку после всех попыток.
        /// </exception>
        public static async Task DisconnectPointFromBusBAsync(PointModel point, IUserInteractionService messageService, bool revers)
        {
          if (!revers)
          {
            var module = EquipmentService.GetModuleByPoint(point);
            await module.PointManager.DisconnectRelayAsync(bus: BusPoint.B, point.PointNumber, messageService);
          }
          else
          {
            await DisconnectPointFromBusAAsync(point, messageService, false);
          }
        }

        /// <summary>
        /// Отключает указанную точку от шины B через соответствующий модуль коммутации.
        /// В случае неудачи предлагает пользователю повторить попытку.
        /// </summary>
        /// <param name="point">Точка, которую необходимо отключить от шины A.</param>
        /// <param name="messageService">Сервис для отображения сообщений и взаимодействия с пользователем.</param>
        /// <exception cref="RelayControlException">
        /// Выбрасывается при невозможности отключить точку после всех попыток.
        /// </exception>
        public static async Task SwitchPointFromBusAToBAsync(PointModel point, IUserInteractionService messageService, bool revers)
        {
          if (!revers)
          {
            var module = EquipmentService.GetModuleByPoint(point);
            await module.PointManager.ConnectingPointToNewBus(bus: BusPoint.B, point.PointNumber, messageService);
          }
          else
          {
            await SwitchPointFromBusBToAAsync(point, messageService, false);
          }
        }

        /// <summary>
        /// Отключает указанную точку от шины B через соответствующий модуль коммутации.
        /// В случае неудачи предлагает пользователю повторить попытку.
        /// </summary>
        /// <param name="point">Точка, которую необходимо отключить от шины A.</param>
        /// <param name="messageService">Сервис для отображения сообщений и взаимодействия с пользователем.</param>
        /// <exception cref="RelayControlException">
        /// Выбрасывается при невозможности отключить точку после всех попыток.
        /// </exception>
        public static async Task SwitchPointFromBusBToAAsync(PointModel point, IUserInteractionService messageService, bool revers)
        {
          if (!revers)
          {
            var module = EquipmentService.GetModuleByPoint(point);
            await module.PointManager.ConnectingPointToNewBus(bus: BusPoint.A, point.PointNumber, messageService);
          }
          else
          {
            await SwitchPointFromBusAToBAsync(point, messageService, false);
          }
        }

        /// <summary>
        /// Выполняет сброс состояния всех точек коммутации.
        /// Отключает все точки во всех указанных модулях реле, приводя систему в исходное безопасное состояние.
        /// </summary>
        /// <param name="relaySwitchModules">
        /// Набор модулей коммутации реле, для которых требуется выполнить сброс точек.
        /// </param>
        /// <param name="userMessageService">
        /// Сервис отображения сообщений и взаимодействия с пользователем.
        /// </param>
        public static async Task ResetAllPointsAsync(IEnumerable<IRelaySwitchModule> relaySwitchModules, IUserInteractionService userMessageService)
        {
          await ExecutionMessages.PublishPointsResetAsync(userMessageService);

          foreach (var module in relaySwitchModules)
          {
            await module.PointManager.DisconnectingAllPoint(userMessageService);
          }
        }

        /// <summary>
        /// Собирает список всех точек измерения из схемы команды.
        /// </summary>
        /// <param name="command">
        /// Объект, содержащий схему измерений.
        /// </param>
        /// <returns>
        /// Список всех точек измерения, найденных в схеме.
        /// Если схема отсутствует, возвращается пустой список.
        /// </returns>
        public static List<PointModel> CollectPoints(IHasScheme command)
        {
          return command.Scheme?.GroupModels?
                .SelectMany(g => g?.ChainModels ?? Enumerable.Empty<ChainModel>())
                .SelectMany(c => c?.PointModels ?? Enumerable.Empty<PointModel>())
                .ToList()
                ?? new List<PointModel>();
        }
      }

      /// <summary>
      /// Обеспечивает подключение, отключение и переключение всех точек цепи между шинами A и B через соответствующие модули реле. 
      /// Поддерживает реверсивную логику выполнения операций и взаимодействие с пользователем при ошибках коммутации.
      /// </summary>
      internal static class ChainManager
      {
        /// <summary>
        /// Подключает указанную точку к шине A через соответствующий модуль коммутации.
        /// В случае неудачи предлагает пользователю повторить попытку.
        /// </summary>
        /// <param name="point">Точка, которую необходимо подключить к шине A.</param>
        /// <param name="messageService">Сервис для отображения сообщений и взаимодействия с пользователем.</param>
        /// <exception cref="RelayControlException">
        /// Выбрасывается при невозможности подключения точки после всех попыток.
        /// </exception>
        public static async Task ConnectChainToBusAAsync(ChainModel points, IUserInteractionService messageService, bool revers)
        {
          if (!revers)
          {
            await RelayPointBatchCommutator.ConnectPointsAsync(points.PointModels, BusPoint.A, messageService);
          }
          else
          {
            await ConnectChainToBusBAsync(points, messageService, false);
          }
        }

        /// <summary>
        /// Подключает указанную точку к шине B через соответствующий модуль коммутации.
        /// В случае неудачи предлагает пользователю повторить попытку.
        /// </summary>
        /// <param name="point">Точка, которую необходимо подключить к шине B.</param>
        /// <param name="messageService">Сервис для отображения сообщений и взаимодействия с пользователем.</param>
        /// <exception cref="RelayControlException">
        /// Выбрасывается при невозможности подключения точки после всех попыток.
        /// </exception>
        public static async Task ConnectChainToBusBAsync(ChainModel points, IUserInteractionService messageService, bool revers)
        {
          if (!revers)
          {
            await RelayPointBatchCommutator.ConnectPointsAsync(points.PointModels, BusPoint.B, messageService);
          }
          else
          {
            await ConnectChainToBusAAsync(points, messageService, false);
          }
        }

        /// <summary>
        /// Отключает указанную точку от шины B через соответствующий модуль коммутации.
        /// В случае неудачи предлагает пользователю повторить попытку.
        /// </summary>
        /// <param name="point">Точка, которую необходимо отключить от шины A.</param>
        /// <param name="messageService">Сервис для отображения сообщений и взаимодействия с пользователем.</param>
        /// <exception cref="RelayControlException">
        /// Выбрасывается при невозможности отключить точку после всех попыток.
        /// </exception>
        public static async Task DisconnectChainFromBusBAsync(ChainModel points, IUserInteractionService messageService, bool revers)
        {
          if (!revers)
          {
            await RelayPointBatchCommutator.DisconnectPointsAsync(points.PointModels, BusPoint.B, messageService);
          }
          else
          {
            await DisconnectChainFromBusAAsync(points, messageService, false);
          }
        }

        /// <summary>
        /// Отключает указанную точку от шины A через соответствующий модуль коммутации.
        /// В случае неудачи предлагает пользователю повторить попытку.
        /// </summary>
        /// <param name="point">Точка, которую необходимо отключить от шины A.</param>
        /// <param name="messageService">Сервис для отображения сообщений и взаимодействия с пользователем.</param>
        /// <exception cref="RelayControlException">
        /// Выбрасывается при невозможности отключить точку после всех попыток.
        /// </exception>
        public static async Task DisconnectChainFromBusAAsync(ChainModel points, IUserInteractionService messageService, bool revers)
        {
          if (!revers)
          {
            await RelayPointBatchCommutator.DisconnectPointsAsync(points.PointModels, BusPoint.A, messageService);
          }
          else
          {
            await DisconnectChainFromBusBAsync(points, messageService, false);
          }
        }

        /// <summary>
        /// Отключает указанную точку от шины B через соответствующий модуль коммутации.
        /// В случае неудачи предлагает пользователю повторить попытку.
        /// </summary>
        /// <param name="point">Точка, которую необходимо отключить от шины A.</param>
        /// <param name="messageService">Сервис для отображения сообщений и взаимодействия с пользователем.</param>
        /// <exception cref="RelayControlException">
        /// Выбрасывается при невозможности отключить точку после всех попыток.
        /// </exception>
        public static async Task SwitchChainFromBusAToBAsync(ChainModel chain, IUserInteractionService messageService, bool revers)
        {
          if (!revers)
          {
            foreach (var point in chain.PointModels)
            {
              var module = EquipmentService.GetModuleByPoint(point);
              await module.PointManager.ConnectingPointToNewBus(bus: BusPoint.B, point.PointNumber, messageService);
            }
          }
          else
          {
            await SwitchChainFromBusBToAAsync(chain, messageService, false);
          }
        }

        /// <summary>
        /// Отключает указанную точку от шины B через соответствующий модуль коммутации.
        /// В случае неудачи предлагает пользователю повторить попытку.
        /// </summary>
        /// <param name="point">Точка, которую необходимо отключить от шины A.</param>
        /// <param name="messageService">Сервис для отображения сообщений и взаимодействия с пользователем.</param>
        /// <exception cref="RelayControlException">
        /// Выбрасывается при невозможности отключить точку после всех попыток.
        /// </exception>
        public static async Task SwitchChainFromBusBToAAsync(ChainModel chain, IUserInteractionService messageService, bool revers)
        {
          if (!revers)
          {
            foreach (var point in chain.PointModels)
            {
              var module = EquipmentService.GetModuleByPoint(point);
              await module.PointManager.ConnectingPointToNewBus(bus: BusPoint.A, point.PointNumber, messageService);
            }
          }
          else
          {
            await SwitchChainFromBusAToBAsync(chain, messageService, false);
          }
        }
      }

      /// <summary>
      /// Обеспечивает подключение и отключение всех точек, входящих в группу цепей, к шинам A и B через модули реле.
      /// Поддерживает реверсивную логику переключения шин и взаимодействие с пользователем при ошибках коммутации.
      /// </summary>
      internal static class GroupManager
      {
        /// <summary>
        /// Подключает указанные точки к шине A через соответствующий модуль коммутации.
        /// В случае неудачи предлагает пользователю повторить попытку.
        /// </summary>
        /// <param name="groupChains">Группа цепей, которую необходимо подключить к шине B.</param>
        /// <param name="messageService">Сервис для отображения сообщений и взаимодействия с пользователем.</param>
        /// <exception cref="RelayControlException">
        /// Выбрасывается при невозможности подключения точки после всех попыток.
        public static async Task ConnectAllFromBusBAsync(GroupModel groupChains, IUserInteractionService messageService, bool revers)
        {
          if (!revers)
          {
            await RelayPointBatchCommutator.ConnectPointsAsync(GetPoints(groupChains), BusPoint.B, messageService);
          }
          else
          {
            await ConnectAllFromBusAAsync(groupChains, messageService, false);
          }
        }

        /// <summary>
        /// Подключает указанные точки к шине A через соответствующий модуль коммутации.
        /// В случае неудачи предлагает пользователю повторить попытку.
        /// </summary>
        /// <param name="groupChains">Группа цепей, которую необходимо подключить к шине B.</param>
        /// <param name="messageService">Сервис для отображения сообщений и взаимодействия с пользователем.</param>
        /// <exception cref="RelayControlException">
        /// Выбрасывается при невозможности подключения точки после всех попыток.
        public static async Task ConnectAllFromBusAAsync(GroupModel groupChains, IUserInteractionService messageService, bool revers)
        {
          if (!revers)
          {
            await RelayPointBatchCommutator.ConnectPointsAsync(GetPoints(groupChains), BusPoint.A, messageService);
          }
          else
          {
            await ConnectAllFromBusBAsync(groupChains, messageService, false);
          }
        }

        /// <summary>
        /// Отключает указанные точки от шины A через соответствующий модуль коммутации.
        /// В случае неудачи предлагает пользователю повторить попытку.
        /// </summary>
        /// <param name="groupChains">Группа цепей, которую необходимо отключить от шины A.</param>
        /// <param name="messageService">Сервис для отображения сообщений и взаимодействия с пользователем.</param>
        /// <exception cref="RelayControlException">
        /// Выбрасывается при невозможности отключить точку после всех попыток.
        /// </exception>
        public static async Task DisconnectAlPointlFromBusAAsync(GroupModel groupChains, IUserInteractionService messageService, bool revers)
        {
          if (!revers)
          {
            await RelayPointBatchCommutator.DisconnectPointsAsync(GetPoints(groupChains), BusPoint.A, messageService);
          }
          else
          {
            await DisconnectAllPointFromBusBAsync(groupChains, messageService, false);
          }
        }

        /// <summary>
        /// Отключает указанные точки от шины B через соответствующий модуль коммутации.
        /// В случае неудачи предлагает пользователю повторить попытку.
        /// </summary>
        /// <param name="groupChains">Группа цепей, которую необходимо отключить от шины A.</param>
        /// <param name="messageService">Сервис для отображения сообщений и взаимодействия с пользователем.</param>
        /// <exception cref="RelayControlException">
        /// Выбрасывается при невозможности отключить точку после всех попыток.
        /// </exception>
        public static async Task DisconnectAllPointFromBusBAsync(GroupModel groupChains, IUserInteractionService messageService, bool revers)
        {
          if (!revers)
          {
            await RelayPointBatchCommutator.DisconnectPointsAsync(GetPoints(groupChains), BusPoint.B, messageService);
          }
          else
          {
            await DisconnectAlPointlFromBusAAsync(groupChains, messageService, false);
          }
        }

        private static IEnumerable<PointModel> GetPoints(GroupModel groupChains)
        {
          return groupChains.ChainModels.SelectMany(chain => chain.PointModels);
        }
      }

      /// <summary>
      /// Определяет набор уникальных модулей коммутации реле, задействованных для указанных точек измерения.
      /// </summary>
      /// <param name="points">
      /// Коллекция точек измерения, для которых требуется определить используемые модули коммутации.
      /// </param>
      /// <param name="context">
      /// Контекст выполнения команды.
      /// </param>
      /// <returns>
      /// Список уникальных модулей коммутации релейных, используемых в процессе выполнения команды.
      /// </returns>
      internal static List<IRelaySwitchModule> PrepareRelayModules(IEnumerable<PointModel> points, CommandExecutionContext context)
      {
        var modules = points
            .Select(EquipmentService.GetModuleByPoint)
            .Where(m => m != null)
            .DistinctBy(m => (m.NumberChassis, m.Number))
            .ToList();

        return modules;
      }
    }

    /// <summary>
    /// Менеджер коммутации модулей и устройств.
    /// Определяет сценарии подключения измерительных и испытательных устройств к шинам A и B.
    /// </summary>
    internal static class SwitchModuleManager
    {
      /// <summary>
      /// Менеджер коммутации устройств на шины.
      /// Обеспечивает подключение и отключение измерительных и испытательных устройств к шинам A и B.
      /// </summary>
      internal static class DeviceConnectionManager
      {
        /// <summary>
        /// Выполняет коммутацию мультиметра на шины A и B. Подключает устройство к заданной конфигурации шин.
        /// </summary>
        /// <param name="dbc">Коммутируемое устройство.</param>
        /// <param name="userMessageService">
        /// Сервис отображения сообщений и взаимодействия с пользователем.
        /// </param>
        internal static async Task ConnectMultimeter(ISwitchingDevice dbc, IUserInteractionService userMessageService)
        {
          await dbc.ConnectorManager.ConnectMultimeter(SwitchingBusNew.AB1, userMessageService);
        }

        /// <summary>
        /// Выполняет коммутацию установки пробоя на шины.
        /// Подключает испытательное устройство к шинам A1B1.
        /// </summary>
        /// <param name="dbc">Коммутируемое устройство.</param>
        /// <param name="userMessageService">
        /// Сервис отображения сообщений и взаимодействия с пользователем.
        /// </param>
        internal static async Task ConnectBreakdownTester(ISwitchingDevice dbc, IUserInteractionService userMessageService)
        {
          await dbc.ConnectorManager.ConnectBreakdownTester(userMessageService);
        }
      }
    }

    /// <summary>
    /// Отображает сообщение о подготовке измерительных устройств,
    /// если включён вывод параметров выполнения в настройках приложения.
    /// </summary>
    /// <param name="context">
    /// Контекст выполнения команды, содержащий сервис
    /// взаимодействия с пользователем.
    /// </param>
    internal static async Task ShowDevicesPreparationMessageIfNeededAsync(CommandExecutionContext context)
    {
      await ExecutionMessages.PublishDevicesPreparationAsync(context.Console);
    }
  }
}
