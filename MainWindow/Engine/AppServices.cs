using Ask.Core.Services.App;
using Ask.Diagnostics.Abstractions;
using Ask.Support;
using MainWindowProgram.Services;
using MainWindowProgram.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using System.Windows;

namespace MainWindowProgram.Engine
{
  /// <summary>
  /// Регистрирует и инициализирует все основные сервисы приложения.
  /// </summary>
  internal static class AppServices
  {
    /// <summary>
    /// Строит и возвращает ViewModel и USB-сервис для MainWindow.
    /// </summary>
    /// <param name="window">Главное окно приложения.</param>
    /// <returns>Кортеж из ViewModel и UsbServices.</returns>
    public static MainWindowViewModel Build(MainWindow window)
    {
      var multi = new MultiWindowService(window.MultiWindow, window.RunService, window.EditorDocumentService, window.ProtocolViewerService, window.WorkspaceService, window.TranslationService);

      var file = new FileService(window, multi, () => window.IsLocked);

      // TODO : Как толкьо разберусь с MultiWindowService, надо будет пихнуть в синглтон. Интерфейс IMetrologyServiceView
      var metrology = ActivatorUtilities.CreateInstance<MetrologyService>(ServiceLocator.Services, multi);

      var admin = new AdminServices(window, multi);
      var test = new TestService(multi);
      var settings = new SettingsService(multi);
      var windowService = new WindowService(window, () => window.IsLocked, multi.EditorDocumentService);
      var selfTest = new SelfTestServices(multi);
      var crashReporter = ServiceLocator.Services.GetRequiredService<IExceptionDiagnosticReporter>();
      var translation = new TranslationServices(multi, file, crashReporter);
      file.TranslateReviewProgramAsync = translation.BuildReviewProgramAsync;
      file.RunArchivedProgramAsync = translation.RunArchivedProgramAsync;
      var run = new RunServices(multi, file);

      var viewModel = new MainWindowViewModel(
          metrology,
          file,
          test,
          settings,
          admin,
          windowService,
          selfTest,
          translation,
          run
      );

      HelpProvider.RegisterHelp(window);

      return viewModel;
    }
  }
}
