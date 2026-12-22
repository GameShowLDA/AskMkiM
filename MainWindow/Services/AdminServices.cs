using Ask.Core.Shared.Interfaces.DeviceInterfaces.PowerSupply;
using Ask.Core.Shared.Metadata.Enums.UiEnums;
using Ask.Core.Shared.Interfaces.DeviceInterfaces.BreakdownTester;
using Ask.Core.Shared.Interfaces.DeviceInterfaces.Chassis;
using Ask.Core.Shared.Interfaces.DeviceInterfaces.Multimeter;
using Ask.Core.Shared.Interfaces.DeviceInterfaces.RelaySwitchModule;
using Ask.Core.Shared.Interfaces.DeviceInterfaces.SwitchingDevice;
using Ask.DataBase.Engine.Static.Devices;
using Ask.Core.Services.App;
using Ask.Core.Services.Config.AppSettings;
using Ask.Core.Shared.Metadata.Enums.RoleEnums;
using Ask.Support.ReleaseNotes;
using Ask.UI.Features.Notifications.Models;
using Ask.UI.Infrastructure.UI.Overlay.Notifications.Runtime;
using System.IO;
using System.Text.Json;
using Ask.UI.Features.ServiceTools.Gpt;
using Ask.UI.Features.ServiceTools.SwitchingDevice;
using MainWindowProgram.Test.Protocol;
using UI.Controls.AdminPanel;
using UI.Controls.DeviceHealthView;
using UI.Controls.Settings.Protocol;
using static UI.Components.Invoke.OpenFileButton;

namespace MainWindowProgram.Services
{
  /// <summary>
  /// Реализация административных сервисов, предоставляющих доступ к управлению ППУ, логами, отправке команд и работе с USB.
  /// </summary>
  public class AdminServices
  {
    /// <summary>
    /// Сервис для управления многооконным интерфейсом.
    /// </summary>
    private readonly MultiWindowService _multiWindow;
    private MainWindowProgram.Views.AutoTests.AutoTestsView? _autoTests;
    private DataBaseView? _database;

    /// <summary>
    /// Инициализирует новый экземпляр класса <see cref="AdminServices"/>.
    /// </summary>
    /// <param name="mainWindow">Главное окно приложения.</param>
    /// <param name="multiWindow">Сервис управления многооконным интерфейсом.</param>
    public AdminServices(MainWindow mainWindow, MultiWindowService multiWindow)
    {
      _multiWindow = multiWindow;

      void UpdateAdminViewsAccess()
      {
        if (!mainWindow.Dispatcher.CheckAccess())
        {
          _ = mainWindow.Dispatcher.InvokeAsync(UpdateAdminViewsAccess);
          return;
        }

        if (_database is { } database)
        {
          _database = null;
          database.Dispose();
          _ = _multiWindow.WorkspaceService.RemoveControlAsync(database);
        }

        bool allowed = RoleAuthorizationConfig.CurrentRole == RoleType.Root;
        mainWindow.AutoTestsMenuItem.Visibility = allowed ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;
        if (allowed || _autoTests == null) return;

        var view = _autoTests;
        _autoTests = null;
        view.RevokeAccess();
        _ = _multiWindow.WorkspaceService.RemoveControlAsync(view);
      }

      RoleAuthorizationConfig.CurrentRoleChanged += UpdateAdminViewsAccess;
      mainWindow.Closing += (_, e) =>
      {
        if (!e.Cancel && _database?.CanClose() == false)
          e.Cancel = true;
      };
      mainWindow.Closed += (_, _) =>
      {
        RoleAuthorizationConfig.CurrentRoleChanged -= UpdateAdminViewsAccess;
        _autoTests?.RevokeAccess();
        _database?.Dispose();
      };
      UpdateAdminViewsAccess();
    }

    /// <summary>
    /// Открывает элемент управления для работы с программируемой пробойной установкой (ППУ).
    /// </summary>
    /// <returns>Задача, представляющая асинхронную операцию.</returns>
    public void OpenGptServiceAsync() =>
      _multiWindow.WorkspaceService.AddControl(
        "GptManagement",
        new GPTPunchControl(GetGptAsync),
        TypeWindow.DeviceControl);

    public void OpenAutoTests()
    {
      if (RoleAuthorizationConfig.CurrentRole != RoleType.Root) return;
      _autoTests ??= new MainWindowProgram.Views.AutoTests.AutoTestsView();
      _multiWindow.WorkspaceService.AddControl("Автотесты", _autoTests, TypeWindow.Settings);
    }

    public async Task StartConsoleTest() => await Test.ConsoleTest.TestData.PrintTestData();

    /// <summary>Сбрасывает просмотр установленной версии для root и обновляет кнопку главного экрана.</summary>
    /// <returns>Задача сохранения сброса отметки просмотра.</returns>
    public async Task ResetReleaseNotesViewAsync()
    {
      if (RoleAuthorizationConfig.CurrentRole != RoleType.Root) return;
      string version = ApplicationBuildInfo.Current.Version;
      try
      {
        await Task.Run(() => ReleaseNotesReadStateStore.Default.ResetViewed(nameof(RoleType.Root), version));
        NotificationHostService.Instance.Show("Что нового",
          $"Просмотр версии {version} для root сброшен. Кнопка доступна на главном экране.",
          NotificationType.Success);
      }
      catch (Exception exception) when (exception is JsonException or InvalidDataException or IOException or UnauthorizedAccessException)
      {
        Ask.LogLib.LoggerUtility.LogException(exception, customMessage: "Не удалось сбросить просмотр истории выпусков.");
        NotificationHostService.Instance.Show("Что нового", "Не удалось сбросить просмотр. Подробности в журнале.",
          NotificationType.Error);
      }
    }

    /// <summary>
    /// Открывает сервисные утилиты в отдельной вкладке рабочего пространства.
    /// </summary>
    public void OpenServiceUtilities() =>
      _multiWindow.WorkspaceService.AddControl(
        "Сервисные утилиты",
        new ServiceUtilitiesControl(
          GetGptAsync,
          GetSwitchingDeviceAsync,
          GetRelaySwitchModulesAsync,
          GetMultimetersAsync,
          GetChassisAsync,
          GetPowerSuppliesAsync),
        TypeWindow.Settings);

    /// <summary>
    /// Возвращает сохранённые внешние источники питания.
    /// </summary>
    /// <param name="token">Токен отмены загрузки.</param>
    /// <returns>Настроенные внешние источники.</returns>
    private static async Task<IReadOnlyList<IPowerSupply>> GetPowerSuppliesAsync(CancellationToken token)
      => await PowerSupplies.GetAllAsync(token);

    /// <summary>
    /// Возвращает пробойную установку, настроенную для первого шасси.
    /// </summary>
    /// <returns>Найденная пробойная установка или <see langword="null"/>.</returns>
    private static async Task<IBreakdownTester?> GetGptAsync()
    {
      return (await BreakdownTesters.GetDevicesByNumberChassisAsync(1))
        .FirstOrDefault();
    }

    /// <summary>
    /// Возвращает устройство коммутации шин, настроенное для первого шасси.
    /// </summary>
    /// <returns>Найденное устройство коммутации шин или <see langword="null"/>.</returns>
    private static async Task<ISwitchingDevice?> GetSwitchingDeviceAsync()
    {
      return (await SwitchingDevices.GetDevicesByNumberChassisAsync(1))
        .FirstOrDefault();
    }

    /// <summary>
    /// Возвращает модули коммутации реле, настроенные для первого шасси.
    /// </summary>
    /// <returns>Модули коммутации реле первого шасси.</returns>
    private static async Task<IReadOnlyList<IRelaySwitchModule>> GetRelaySwitchModulesAsync()
    {
      return await RelaySwitchModules.GetDevicesByNumberChassisAsync(1);
    }

    /// <summary>
    /// Возвращает мультиметры, настроенные для первого шасси.
    /// </summary>
    /// <returns>Мультиметры первого шасси.</returns>
    private static async Task<IReadOnlyList<IMultimeter>> GetMultimetersAsync()
    {
      return await FastMeters.GetDevicesByNumberChassisAsync(1);
    }

    /// <summary>
    /// Возвращает первый настроенный контроллер шасси.
    /// </summary>
    /// <returns>Контроллер шасси или <see langword="null"/>.</returns>
    private static async Task<IChassisManager?> GetChassisAsync()
    {
      return (await ChassisManagers.GetAllAsync()).FirstOrDefault();
    }

    /// <summary>
    /// Открывает административный интерфейс базы данных в отдельной вкладке рабочего пространства.
    /// </summary>
    public void OpenDatabase()
    {
      if (RoleAuthorizationConfig.CurrentRole == null || !AdminConfig.GetAdminRights()) return;
      if (_database == null || _database.IsDisposed)
        _database = new DataBaseView();
      _multiWindow.WorkspaceService.AddControl("База данных", _database, TypeWindow.Settings);
    }

    public void ProtocolTest() => _multiWindow.WorkspaceService.AddControl("Тест протокола", new TestProtocol(), TypeWindow.DeviceControl);
    public void ProtocolBaseTest() => _multiWindow.WorkspaceService.AddControl("Тест теста протокола", new ProtocolTemplateEditorControl(), TypeWindow.DeviceControl);
  }
}
