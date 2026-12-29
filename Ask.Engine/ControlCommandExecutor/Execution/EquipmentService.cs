using Ask.Core.Shared.DTO.Devices.RelaySwitchModule;
using Ask.Core.Services.Devices;
using Ask.Core.Shared.Interfaces.DeviceInterfaces;
using Ask.Core.Shared.Interfaces.DeviceInterfaces.BreakdownTester;
using Ask.Core.Shared.Interfaces.DeviceInterfaces.Multimeter;
using Ask.Core.Shared.Interfaces.DeviceInterfaces.RelaySwitchModule;
using Ask.Core.Shared.Interfaces.DeviceInterfaces.SwitchingDevice;
using Ask.Core.Shared.Interfaces.UiInterfaces;
using Ask.DataBase.Engine.Static.Devices;
using Ask.Engine.ControlCommandAnalyser.Model;

namespace Ask.Engine.ControlCommandExecutor.Execution
{
  /// <summary>
  /// Статический сервис для анализа и хранения используемого оборудования на основе точек подключения.
  /// Выполняет валидацию наличия шасси, модулей МКР и их инициализацию.
  /// </summary>
  public static class EquipmentService
  {
    /// <summary>Поставщик конфигурации оборудования; изолирует тесты от рабочей БД и реальных устройств.</summary>
    internal sealed record EquipmentLookup(
      Func<int, Task<bool>> ChassisExists,
      Func<int, Task<IReadOnlyList<IRelaySwitchModule>>> RelayModules,
      Func<int, Task<ISwitchingDevice?>> SwitchingDevice)
    {
      internal static EquipmentLookup Default { get; } = new(
        async chassis => await ChassisManagers.GetByNumberAsync(chassis) != null,
        async chassis => await RelaySwitchModules.GetDevicesByNumberChassisAsync(chassis),
        async chassis => (await SwitchingDevices.GetDevicesByNumberChassisAsync(chassis)).FirstOrDefault());
    }
    /// <summary>
    /// Список всех валидных модулей коммутации реле (МКР), найденных в конфигурации.
    /// Если при анализе возникли ошибки — значение будет <c>null</c>.
    /// </summary>
    public static List<IRelaySwitchModule>? ValidRelayModules { get; private set; }
    public static ISwitchingDevice? ValidSwitchingDevice { get; private set; }

    /// <summary>
    /// Сохранённый экземпляр пробойной установки (BreakdownTester), получаемый по запросу.
    /// </summary>
    private static IBreakdownTester? ValidBreakdownTester { get; set; }

    /// <summary>
    /// Сохранённый экземпляр быстрого измерителя (FastMeter), получаемый по запросу.
    /// </summary>
    private static IMultimeter? ValidFastMeter { get; set; }

    /// <summary>
    /// Устройства, использованные текущей программой контроля.
    /// </summary>
    private static readonly List<IDevice> UsedDevices = new();

    /// <summary>
    /// Сохранённый список точек подключения, переданных при вызове <see cref="AnalyzePoints"/>.
    /// Используется для повторной проверки и валидации.
    /// </summary>
    private static List<PointModel>? AnalyzedPoints { get; set; }

    static private Dictionary<string, string> PointsMap { get; set; } = new();

    /// <summary>
    /// Основной метод анализа точек подключения. Проверяет существование всех шасси и модулей, инициализирует их.
    /// </summary>
    /// <param name="points">Список всех точек подключения для анализа.</param>
    /// <param name="userMessageService">Сервис отображения сообщений пользователю.</param>
    /// <exception cref="Exception">Выбрасывается при наличии ошибок в конфигурации оборудования.</exception>
    public static Task AnalyzePoints(List<PointModel> points, Dictionary<string, string> keyValuePairs, IUserInteractionService userMessageService) =>
      AnalyzePoints(points, keyValuePairs, userMessageService, [], [], EquipmentLookup.Default);

    /// <summary>Инициализирует физические модули ВШ и проверяет явные точки, сохраняя исходную карту РМ без подмены.</summary>
    internal static async Task AnalyzePoints(List<PointModel> points, Dictionary<string, string> keyValuePairs,
      IUserInteractionService userMessageService, IReadOnlyCollection<VshModuleAssignment> requiredModules,
      IReadOnlyCollection<PointModel> explicitPoints, EquipmentLookup lookup)
    {
      var physicalPoints = points.Concat(explicitPoints).Distinct().ToArray();
      var allModules = physicalPoints.Select(point => (point.DeviceNumber, point.ModuleNumber))
        .Concat(requiredModules.Select(module => (module.Chassis, module.Number))).Distinct().ToArray();
      PointsMap = keyValuePairs;
      AnalyzedPoints = null;
      ValidRelayModules = new List<IRelaySwitchModule>();
      ValidBreakdownTester = null;
      ValidFastMeter = null;

      var validChassisNumbers = await CheckChassisManagersAsync(allModules.Select(module => module.Item1).Distinct(),
        userMessageService, lookup);
      if (validChassisNumbers == null)
      {
        ValidSwitchingDevice = null;
        ValidRelayModules = null;
        throw new Exception("Ошибка данных: не найдено одно или несколько устройств шасси.");
      }

      // Вспомогательные шасси физического плана не расширяют выбор УКШ обычных измерений.
      if (!await CheckSwitchingDeviceAsync(GetUniqueDeviceNumbers(points), userMessageService, lookup))
      {
        ValidSwitchingDevice = null;
        ValidRelayModules = null;
        throw new Exception("Ошибка данных: не найдено устройство коммутации.");
      }

      var modules = await CheckRelayModulesAsync(physicalPoints, allModules, validChassisNumbers, userMessageService, lookup);
      if (modules == null)
      {
        ValidSwitchingDevice = null;
        ValidRelayModules = null;
        throw new Exception("Ошибка данных: не найдено одно или несколько модулей коммутации реле.");
      }

      try
      {
        RelayBusSelection.ValidateRuntimeModules(requiredModules, modules);
      }
      catch
      {
        ValidRelayModules = null;
        ValidSwitchingDevice = null;
        throw;
      }
      ValidRelayModules = modules;
      RegisterUsedDevices(modules);
      RegisterUsedDevices([ValidSwitchingDevice]);

      try
      {
        await InitializeModulesAsync(modules, ValidSwitchingDevice, userMessageService);
        AnalyzedPoints = points;
      }
      catch
      {
        ValidRelayModules = null;
        ValidSwitchingDevice = null;
        throw;
      }
    }

    /// <summary>
    /// Проверяет наличие менеджеров шасси, указанных в точках.
    /// </summary>
    /// <param name="allNumbers">Номера всех обязательных шасси РМ и ВШ.</param>
    /// <param name="messageService">Сервис отображения сообщений пользователю.</param>
    /// <param name="lookup">Поставщик текущей конфигурации.</param>
    /// <returns>Список валидных номеров шасси или <c>null</c>, если найдены ошибки.</returns>
    private static async Task<List<int>?> CheckChassisManagersAsync(IEnumerable<int> allNumbers,
      IUserInteractionService messageService, EquipmentLookup lookup)
    {
      var validNumbers = new List<int>();
      bool error = false;

      foreach (var chassisNumber in allNumbers)
      {
        if (!await lookup.ChassisExists(chassisNumber))
        {
          await ValidationMessages.PublishEquipmentConfigurationErrorAsync(
            $"Менеджер шасси {chassisNumber}",
            "Устройство не найдено в конфигурации.",
            messageService);
          error = true;
        }
        else
        {
          validNumbers.Add(chassisNumber);
        }
      }

      return error ? null : validNumbers;
    }

    /// <summary>
    /// Проверяет наличие и корректность модулей коммутации реле (МКР) в конфигурации.
    /// </summary>
    /// <param name="points">Реальные точки РМ и явных шинных команд.</param>
    /// <param name="requiredModules">Все модули, включая вспомогательные блоки использованных групп ВШ.</param>
    /// <param name="validChassis">Список валидных номеров шасси.</param>
    /// <param name="messageService">Сервис отображения сообщений пользователю.</param>
    /// <param name="lookup">Поставщик текущей конфигурации.</param>
    /// <returns>Список валидных модулей или <c>null</c> при ошибках.</returns>
    private static async Task<List<IRelaySwitchModule>?> CheckRelayModulesAsync(IReadOnlyCollection<PointModel> points,
      IReadOnlyCollection<(int DeviceNumber, int ModuleNumber)> requiredModules,
      List<int> validChassis, IUserInteractionService messageService, EquipmentLookup lookup)
    {
      bool error = false;
      var result = new List<IRelaySwitchModule>();

      foreach (var item in requiredModules.Where(module => validChassis.Contains(module.DeviceNumber)))
      {
        var allModules = await lookup.RelayModules(item.DeviceNumber);

        if (allModules == null || allModules.Count == 0)
        {
          await ValidationMessages.PublishEquipmentConfigurationErrorAsync(
            $"Модуль коммутации реле[{item.DeviceNumber}.{item.ModuleNumber}]",
            "Устройство не найдено в конфигурации.",
            messageService);
          error = true;
          continue;
        }

        var module = allModules.FirstOrDefault(m => m.Number == item.ModuleNumber);
        if (module == null)
        {
          await ValidationMessages.PublishEquipmentConfigurationErrorAsync(
            $"Модуль коммутации реле[{item.DeviceNumber}.{item.ModuleNumber}]",
            "Модуль не найден в конфигурации.",
            messageService);
          error = true;
          continue;
        }

        var pointsForModule = points.Where(p => p.DeviceNumber == item.DeviceNumber && p.ModuleNumber == item.ModuleNumber).ToList();
        var invalidPoint = pointsForModule.FirstOrDefault(p => p.PointNumber < 1 || p.PointNumber > module.PointCount);

        if (invalidPoint != null)
        {
          await ValidationMessages.PublishEquipmentConfigurationErrorAsync(
            $"{module.Name}[{item.DeviceNumber}.{item.ModuleNumber}]",
            $"Указана несуществующая точка: {invalidPoint.PointNumber} (максимум {module.PointCount}).",
            messageService);
          error = true;
          continue;
        }

        result.Add(module);
      }

      return error ? null : result;
    }

    /// <summary>
    /// Проверяет наличие устройства коммутации (<see cref="ISwitchingDevice"/>) для одного из валидных шасси.
    /// Сохраняет первый найденный экземпляр в <see cref="ValidSwitchingDevice"/>.
    /// </summary>
    /// <param name="validChassisNumbers">Список номеров шасси, прошедших проверку.</param>
    /// <param name="messageService">Сервис отображения сообщений пользователю.</param>
    /// <returns>
    /// <c>true</c>, если устройство найдено и сохранено; <c>false</c> — если ни одно устройство не найдено.
    /// </returns>
    private static async Task<bool> CheckSwitchingDeviceAsync(List<int> validChassisNumbers, IUserInteractionService messageService,
      EquipmentLookup lookup)
    {
      ValidSwitchingDevice = null;

      foreach (int number in validChassisNumbers)
      {
        var device = await lookup.SwitchingDevice(number);
        if (device != null)
        {
          ValidSwitchingDevice = device;
          return true;
        }
      }

      await ValidationMessages.PublishEquipmentConfigurationErrorAsync(
        "Устройство коммутации",
        "Не найдено ни одно устройство коммутации для переданных шасси.",
        messageService);

      return false;
    }

    /// <summary>
    /// Выполняет инициализацию всех переданных модулей МКР.
    /// </summary>
    /// <param name="modules">Список валидных модулей.</param>
    /// <param name="messageService">Сервис отображения сообщений пользователю.</param>
    /// <exception cref="Exception">Если инициализация любого модуля завершилась неудачей.</exception>
    private static async Task InitializeModulesAsync(List<IRelaySwitchModule> modules, ISwitchingDevice switchingDevice, IUserInteractionService messageService)
    {
      foreach (var module in modules)
      {
        var initialized = await module.ConnectableManager.InitializeAsync(messageService);
        if (!initialized.Connect)
          throw new InvalidOperationException($"Не удалось инициализировать модуль {module.NumberChassis}.{module.Number}.");
      }

      var switchingInitialized = await switchingDevice.ConnectableManager.InitializeAsync(messageService);
      if (!switchingInitialized.Connect)
        throw new InvalidOperationException("Не удалось инициализировать устройство коммутации.");
      await DeviceResetService.ResetDevicesAsync(
        modules.Cast<IDevice>().Append(switchingDevice), messageService,
        cancellationToken: messageService.GetCancellationToken(), requireSuccessfulReset: true);
    }

    /// <summary>
    /// Извлекает список уникальных номеров устройств (шасси) из точек подключения.
    /// </summary>
    /// <param name="points">Список точек подключения.</param>
    /// <returns>Список уникальных номеров шасси.</returns>
    private static List<int> GetUniqueDeviceNumbers(List<PointModel> points) =>
      points.Select(p => p.DeviceNumber).Distinct().ToList();

    /// <summary>Обычные измерители выбираются только в шасси исходной РМ, не вспомогательных групп ВШ.</summary>
    internal static IReadOnlyList<int> GetMeasurementChassisNumbers() =>
      AnalyzedPoints is not null ? GetUniqueDeviceNumbers(AnalyzedPoints) :
        (ValidRelayModules ?? []).Select(module => module.NumberChassis).Distinct().ToArray();

    /// <summary>
    /// Возвращает модуль коммутации реле (МКР), соответствующий указанной точке подключения.
    /// </summary>
    /// <param name="point">Точка подключения.</param>
    /// <returns>
    /// Объект <see cref="IRelaySwitchModule"/>, если найден.
    /// Возвращает <c>null</c>, если <see cref="ValidRelayModules"/> не проинициализирован
    /// или соответствующий модуль не найден.
    /// </returns>
    public static IRelaySwitchModule? GetModuleByPoint(PointModel point)
    {
      if (ValidRelayModules == null)
        return null;

      return ValidRelayModules.FirstOrDefault(m =>
        m.NumberChassis == point.DeviceNumber &&
        m.Number == point.ModuleNumber);
    }

    public static List<IDevice> GetAllDevices()
    {
      return UsedDevices.ToList();
    }

    /// <summary>
    /// Очищает оборудование, зарегистрированное для предыдущей программы контроля.
    /// </summary>
    public static void ClearUsedDevices()
    {
      UsedDevices.Clear();
      ValidRelayModules = null;
      ValidSwitchingDevice = null;
      ValidBreakdownTester = null;
      ValidFastMeter = null;
      AnalyzedPoints = null;
      PointsMap = new Dictionary<string, string>();
    }

    /// <summary>
    /// Возвращает уникальные модули коммутации реле (МКР),
    /// соответствующие переданным точкам подключения.
    /// </summary>
    /// <param name="points">Список точек подключения.</param>
    /// <returns>
    /// Список уникальных объектов <see cref="IRelaySwitchModule"/>,
    /// соответствующих переданным точкам.  
    /// Возвращает пустой список, если <see cref="ValidRelayModules"/> не проинициализирован
    /// или ни один модуль не найден.
    /// </returns>
    public static List<IRelaySwitchModule> GetUniqueModulesByPoints(IEnumerable<PointModel> points)
    {
      if (points == null || ValidRelayModules == null)
        return new List<IRelaySwitchModule>();

      return points
        .Select(GetModuleByPoint)
        .Where(m => m != null)
        .DistinctBy(m => (m.NumberChassis, m.Number))
        .ToList()!;
    }

    /// <summary>
    /// Возвращает сохранённое устройство коммутации, найденное при анализе точек.
    /// </summary>
    /// <returns>Объект <see cref="ISwitchingDevice"/>.</returns>
    /// <exception cref="Exception">Если <see cref="ValidSwitchingDevice"/> не инициализировано.</exception>
    public static ISwitchingDevice GetSwitchingDevice()
    {
      return ValidSwitchingDevice ?? throw new Exception("Устройство коммутации не инициализировано. Необходимо вызвать AnalyzePoints.");
    }

    /// <summary>
    /// Возвращает пробойную установку для используемого шасси.
    /// </summary>
    /// <param name="messageService">Сервис отображения сообщений пользователю.</param>
    /// <returns>
    /// Задача, результат которой содержит экземпляр <see cref="IBreakdownTester"/>.
    /// </returns>
    /// <exception cref="Exception">
    /// Выбрасывается, если модули релейной коммутации не инициализированы или пробойная установка не найдена.
    /// </exception>
    public static async Task<IBreakdownTester> GetBreakdownTesterOrThrow(IUserInteractionService messageService = null)
    {
      if (ValidBreakdownTester != null)
        return ValidBreakdownTester;

      if (ValidRelayModules == null || ValidRelayModules.Count == 0)
        throw new Exception("Модули МКР не инициализированы. Необходимо вызвать AnalyzePoints.");

      var chassisNumbers = GetMeasurementChassisNumbers();

      foreach (var number in chassisNumbers)
      {
        var tester = (await BreakdownTesters.GetDevicesByNumberChassisAsync(number)).FirstOrDefault();
        if (tester != null)
        {
          ValidBreakdownTester = tester;
          RegisterUsedDevices([tester]);
          return tester;
        }
      }
      if (messageService != null)
      {
        await ValidationMessages.PublishEquipmentConfigurationErrorAsync(
          "Пробойная установка",
          "Не найдено устройство пробойной установки (BreakdownTester) для используемых шасси.",
          messageService);
      }

      throw new Exception("Ошибка конфигурации: не найдено устройство пробойной установки.");
    }

    /// <summary>
    /// Возвращает быстрый измеритель для используемого шасси.
    /// </summary>
    /// <param name="messageService">Сервис отображения сообщений пользователю.</param>
    /// <returns>
    /// Задача, результат которой содержит экземпляр <see cref="IMultimeter"/>.
    /// </returns>
    /// <exception cref="Exception">
    /// Выбрасывается, если модули релейной коммутации не инициализированы или быстрый измеритель не найден.
    /// </exception>
    public static async Task<IMultimeter> GetFastMeterOrThrow(IUserInteractionService messageService)
    {
      if (ValidFastMeter != null)
        return ValidFastMeter;

      if (ValidRelayModules == null || ValidRelayModules.Count == 0)
        throw new Exception("Модули МКР не инициализированы. Необходимо вызвать AnalyzePoints.");

      var chassisNumbers = GetMeasurementChassisNumbers();

      foreach (var number in chassisNumbers)
      {
        var meter = (await FastMeters.GetDevicesByNumberChassisAsync(number)).FirstOrDefault();
        if (meter != null)
        {
          ValidFastMeter = meter;
          RegisterUsedDevices([meter]);
          return meter;
        }
      }

      await ValidationMessages.PublishEquipmentConfigurationErrorAsync(
        "Быстрый измеритель",
        "Не найдено устройство быстрого измерителя (FastMeter) для используемых шасси.",
        messageService);

      throw new Exception("Ошибка конфигурации: не найдено устройство быстрого измерителя.");
    }

    internal static void RegisterUsedDevices(IEnumerable<IDevice?> devices)
    {
      foreach (var device in devices.Where(static device => device != null).Cast<IDevice>())
      {
        bool alreadyRegistered = UsedDevices.Any(used =>
          used.DeviceType == device.DeviceType
          && used.Number == device.Number
          && used.ConnectionDetails == device.ConnectionDetails
          && (used is not IAttachableDevice usedAttachable
              || device is not IAttachableDevice deviceAttachable
              || usedAttachable.NumberChassis == deviceAttachable.NumberChassis));

        if (!alreadyRegistered)
        {
          UsedDevices.Add(device);
        }
      }
    }

    /// <summary>
    /// Проверяет, что все указанные точки ранее были переданы в <see cref="AnalyzePoints"/>.
    /// Использует только <see cref="AnalyzedPoints"/> без проверки модулей.
    /// Если хотя бы одна точка не найдена — выбрасывает исключение и выводит сообщение.
    /// </summary>
    /// <param name="points">Список точек для проверки.</param>
    /// <param name="messageService">Сервис отображения сообщений.</param>
    /// <returns>Задача, представляющая завершение проверки.</returns>
    /// <exception cref="Exception">Если хотя бы одна точка не найдена.</exception>
    public static async Task ValidatePointsExistInAnalyzedPointsAsync(List<PointModel> points, IUserInteractionService messageService)
    {
      if (AnalyzedPoints == null)
        throw new Exception("Список точек не инициализирован. Необходимо вызвать AnalyzePoints.");

      foreach (var point in points)
      {
        bool pointExists = AnalyzedPoints.Any(p =>
          p.DeviceNumber == point.DeviceNumber &&
          p.ModuleNumber == point.ModuleNumber &&
          p.PointNumber == point.PointNumber);

        if (!pointExists)
        {
          await ValidationMessages.PublishEquipmentConfigurationErrorAsync(
            $"Системная ошибка при трансляции: [{point.DeviceNumber}.{point.ModuleNumber}.{point.PointNumber}]",
            "Точка такая-то не существует.",
            messageService);

          throw new Exception($"Системная ошибка при трансляции: [{point.DeviceNumber}.{point.ModuleNumber}.{point.PointNumber}]");
        }
      }
    }

    /// <summary>
    /// Возвращает ключ из <see cref="PointsMap"/>, соответствующий переданной точке.
    /// Поскольку словарь построен по строкам, выполняется поиск по совпадению параметров точки.
    /// </summary>
    /// <param name="point">Искомая точка.</param>
    /// <returns>Ключ, если найден; <c>null</c> если не найден.</returns>
    public static string? GetPointKey(PointModel point)
    {
      foreach (var kvp in PointsMap)
      {
        var value = kvp.Value;

        var parts = value.Split('.');
        if (parts.Length != 3)
          continue;

        if (int.TryParse(parts[0], out int device)
         && int.TryParse(parts[1], out int module)
         && int.TryParse(parts[2], out int number))
        {
          if (point.DeviceNumber == device &&
              point.ModuleNumber == module &&
              point.PointNumber == number)
          {
            return kvp.Key;
          }
        }
      }

      return null;
    }

    /// <summary>
    /// Возвращает все точки из AnalyzePoints, которые идут до указанной точки по порядку.
    /// Используется для определения ранее замкнутых точек.
    /// </summary>
    /// <param name="currentChain">Текущая цепь, относительно которой выбираются предыдущие.</param>
    /// <returns>Список точек, предшествующих указанной точке в AnalyzePoints.</returns>
    public static GroupModel GetDisconnectChainsBefore(SchemeModel schemeModel, ChainModel currentChain)
    {
      List<ChainModel> result = new();
      foreach (var chain in schemeModel.GetPointsDisconnected().ChainModels)
      {
        if (chain == currentChain)
        {
          return new GroupModel(result);
        }
        else
        {
          result.Add(chain);
        }
      }

      return new GroupModel(result);
    }

    /// <summary>
    /// Возвращает все точки из AnalyzePoints, которые идут до указанной точки по порядку.
    /// Используется для определения ранее замкнутых точек.
    /// </summary>
    /// <param name="currentPoint">Текущая точка, относительно которой выбираются предыдущие.</param>
    /// <returns>Список точек, предшествующих указанной точке в AnalyzePoints.</returns>
    public static List<PointModel> GetPointsBefore(List<PointModel> analyzedPoints, PointModel currentPoint)
    {
      if (analyzedPoints == null)
        throw new Exception("Список точек не инициализирован. Необходимо вызвать AnalyzePoints.");

      var index = analyzedPoints.FindIndex(p =>
        p.DeviceNumber == currentPoint.DeviceNumber &&
        p.ModuleNumber == currentPoint.ModuleNumber &&
        p.PointNumber == currentPoint.PointNumber);

      if (index < 0)
        throw new Exception($"Указанная точка [{currentPoint.DeviceNumber}.{currentPoint.ModuleNumber}.{currentPoint.PointNumber}] не найдена в AnalyzePoints.");

      return analyzedPoints.Take(index).ToList();
    }
  }
}
