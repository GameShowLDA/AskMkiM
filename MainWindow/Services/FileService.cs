using Ask.Core.Services.Config.AppSettings;
using Ask.Core.Services.EventCore.Adapters;
using Ask.Core.Services.EventCore.Events;
using Ask.Core.Services.EventCore.Services;
using Ask.Core.Services.FileFormats.Apk;
using Ask.Core.Services.FileFormats.Opk;
using Ask.Core.Services.FilesUtility;
using Ask.Core.Services.Protocols;
using Ask.Core.Shared.DTO.Protocol;
using Ask.Core.Shared.Metadata.Enums.UiEnums;
using Ask.Core.Shared.Metadata.Static;
using Ask.Core.Shared.Metadata.View.EditorHost.TextEditor;
using Ask.UI.Controls.ProtocolNew;
using Ask.UI.Features.Archive.Application;
using Ask.UI.Features.Archive.Services;
using Ask.UI.Features.Archive.Views;
using MainWindowProgram.Services.Conversion;
using MainWindowProgram.Windows;
using Microsoft.Win32;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using UI.Components;
using Ask.UI.Features.FileComparison.Views;
using Ask.UI.Features.ProtocolNew.Archive;
using UI.Controls.ProtocolArchive;
using UI.Controls.TextEditorControl;
using static Ask.Core.Services.EventCore.Events.ExecutionEvents;
using static Ask.LogLib.LoggerUtility;

namespace MainWindowProgram.Services
{
  /// <summary>
  /// Реализация сервиса для работы с файлами.
  /// Содержит команды и методы для открытия, создания, сохранения, печати, поиска и других операций с файлами.
  /// </summary>
  public class FileService
  {
    /// <summary>
    /// Сервис управления многооконным интерфейсом.
    /// </summary>
    private readonly MultiWindowService _multiWindow;

    private readonly MainWindow _mainWindow;

    /// <summary>
    /// Делегат, предоставляющий актуальное значение состояния блокировки приложения.
    /// </summary>
    private readonly Func<bool> _isLockedProvider;
    private readonly IOpkToPkConverter _opkToPkConverter;
    private readonly OpkToOpkwConverter _opkToOpkwConverter;
    private readonly PkToOpkwConverter _pkToOpkwConverter;
    private readonly ApkToApkwConverter _apkToApkwConverter;
    private readonly ApkwToApkLegacyExportService _apkwToApkExporter;

    public void ShowSearchPanel() => _mainWindow.ShowSearchPanel();

    private bool _executionInterrupted;

    /// <summary>
    /// Инициализирует новый экземпляр класса <see cref="FileService"/>.
    /// </summary>
    /// <param name="multiWindow">Сервис для работы с окнами редакторов.</param>
    /// <param name="isLockedProvider">Функция, возвращающая признак блокировки интерфейса.</param>
    public FileService(MainWindow mainWindow, MultiWindowService multiWindow, Func<bool> isLockedProvider)
    {
      _multiWindow = multiWindow;
      _mainWindow = mainWindow;
      _isLockedProvider = isLockedProvider;
      _opkToPkConverter = new OpkToPkConverter();
      _pkToOpkwConverter = new PkToOpkwConverter();
      _opkToOpkwConverter = new OpkToOpkwConverter(
        _opkToPkConverter,
        (inputPath, outputDirectory) =>
        {
          var result = _pkToOpkwConverter.Convert(inputPath, outputDirectory);
          return new OpkToOpkwTranslationResult
          {
            OutputPath = result.OutputPath,
            Success = result.Success,
            ErrorMessage = result.ErrorMessage,
            ErrorCount = result.ErrorCount,
          };
        });
      _apkToApkwConverter = new ApkToApkwConverter(
        _opkToPkConverter,
        (inputPath, outputDirectory) =>
        {
          var result = _pkToOpkwConverter.Convert(inputPath, outputDirectory);
          return new ApkToApkwPkConversionResult
          {
            OutputPath = result.OutputPath,
            Success = result.Success,
            ErrorCount = result.ErrorCount,
          };
        },
        () => new ApkwArchiveWriter(),
        ArchiveDirectoryService.ResolveReviewArchivesRootPath);
      _apkwToApkExporter = new ApkwToApkLegacyExportService();

      EventAggregator.Unsubscribe<FileInteractionEvents.ViewProtocol>(e => ViewProtocol(e.Protocol));
      EventAggregator.Subscribe<FileInteractionEvents.ViewProtocol>(e => ViewProtocol(e.Protocol));
      EventAggregator.Subscribe<FileInteractionEvents.ExportProtocolPdf>(e =>
        Application.Current.Dispatcher.Invoke(() =>
          new UI.Services.ProtocolManager.PdfProtocolGenerator().ExportProtocolToPdf(e.FilePath, e.Text)));

      EventAggregator.Unsubscribe<FileInteractionEvents.GetProtocolInfo>(e => OnGetProtocolInfo(e.Protocol));
      EventAggregator.Subscribe<FileInteractionEvents.GetProtocolInfo>(e => OnGetProtocolInfo(e.Protocol));

      EventAggregator.Unsubscribe<ExecutionEvents.ExecutionInterrupted>(OnExecutionInterrupted);
      EventAggregator.Subscribe<ExecutionEvents.ExecutionInterrupted>(OnExecutionInterrupted);

    }

    private void OnGetProtocolInfo(ProtocolModel protocolModel)
    {
      Application.Current.Dispatcher.Invoke(() =>
      {
        bool executionInterrupted = _executionInterrupted;
        _executionInterrupted = false;
        ProtocolInfoWindow protocolInfoWindow = new ProtocolInfoWindow(protocolModel, executionInterrupted);
        Application.Current.MainWindow.Effect = new System.Windows.Media.Effects.BlurEffect();
        bool? dialogResult = protocolInfoWindow.ShowDialog();
        Application.Current.MainWindow.Effect = null;
      });
    }
    private void OnExecutionInterrupted(ExecutionInterrupted interrupted)
    {
      _executionInterrupted = true;
    }

    /// <summary>
    /// Открывает диалог выбора файлов и загружает их в редактор.
    /// </summary>
    public async void OpenFileAsync()
    {
      if (_isLockedProvider())
      {
        Message.MessageBoxCustom.Show("В данный момент идёт работа с аппаратурой! Пожалуйста завершите выполнение!", "Ошибка!", MessageBoxButton.OK);
      }
      else
      {
        OpenFileDialog openFileDialog = new OpenFileDialog
        {
          Filter = "Supported files (*.pk;*.pkw;*.opk;*.opkw;*.asktrace;*.askresult;*.askreport;*.askrun;*.lst;*.lstw;*.rtlst;*.acs;*.txt)|*.pk;*.pkw;*.opk;*.opkw;*.asktrace;*.askresult;*.askreport;*.askrun;*.lst;*.lstw;*.rtlst;*.acs;*.txt|PK/PKW files (*.pk;*.pkw)|*.pk;*.pkw|OPK/OPKW files (*.opk;*.opkw)|*.opk;*.opkw|Protocol files (*.asktrace;*.askresult;*.askreport;*.askrun)|*.asktrace;*.askresult;*.askreport;*.askrun|Legacy protocol files (*.lst;*.lstw;*.rtlst)|*.lst;*.lstw;*.rtlst|ACS files (*.acs)|*.acs|Text files (*.txt)|*.txt|All files (*.*)|*.*",
          Title = "Выберите файл",
          Multiselect = true,
          InitialDirectory = LastDirectoryService.GetLastDirectory()
        };

        if (openFileDialog.ShowDialog() == true)
        {
          string? directory =Path.GetDirectoryName(openFileDialog.FileName);

          if (!string.IsNullOrWhiteSpace(directory))
          {
            LastDirectoryService.SaveLastDirectory(directory);
          }

          foreach (string filePath in openFileDialog.FileNames)
          {
            await OpenFileWithLegacyConversion(filePath);
          }
        }
      }
    }

    /// <summary>
    /// Открывает протокол для просмотра.
    /// </summary>
    /// <param name="protocol">Модель протокола, содержащая данные для отображения.</param>
    /// <remarks>
    /// Если приложение находится в заблокированном состоянии — операция не выполняется,
    /// и пользователю отображается сообщение об ошибке.
    /// </remarks>
    public void ViewProtocol(ProtocolModel protocol)
    {
      if (_isLockedProvider())
      {
        Message.MessageBoxCustom.Show("В данный момент идёт работа с аппаратурой! Пожалуйста завершите выполнение!", "Ошибка!", MessageBoxButton.OK);
      }
      else
      {
        _multiWindow.ProtocolViewerService.ViewProtocol(protocol, ProtocolConfig.GetShowProtocolInSoftware());
      }
    }

    /// <summary>
    /// Открывает указанный файл в редакторе.
    /// </summary>
    /// <param name="filePath">Путь к файлу.</param>
    public void OpenFileAsync(string filePath) => OpenFileAsync(filePath, null);

    public async void OpenFileAsync(string filePath, string? sourceArchiveName)
    {
      if (_isLockedProvider())
      {
        Message.MessageBoxCustom.Show("В данный момент идёт работа с аппаратурой! Пожалуйста завершите выполнение!", "Ошибка!", MessageBoxButton.OK);
      }
      else
      {
        await OpenFileWithLegacyConversion(filePath, sourceArchiveName);
      }
    }

    private async Task OpenFileWithLegacyConversion(string filePath, string? sourceArchiveName = null)
    {
      string extension = Path.GetExtension(filePath);
      if (string.Equals(extension, ProtocolFileExtensions.RunArchive, StringComparison.OrdinalIgnoreCase))
      {
        await OpenRunArchive(filePath);
        return;
      }

      if (ProtocolFileExtensions.IsSummary(extension))
      {
        await OpenLinkedResultProtocol(filePath);
        return;
      }

      if (string.Equals(Path.GetExtension(filePath), ".opk", StringComparison.OrdinalIgnoreCase))
      {
        var convertedPath = ConvertOpkToOpkwForOpen(filePath);
        if (string.IsNullOrWhiteSpace(convertedPath))
        {
          return;
        }

        _multiWindow.EditorDocumentService.OpenFile(convertedPath, sourceArchiveName);
        return;
      }

      _multiWindow.EditorDocumentService.OpenFile(filePath, sourceArchiveName);
    }

    public void OpenRunProtocolsBrowser()
    {
      var browser = new RunProtocolsBrowserControl();
      browser.OpenArchiveRequested += path => _ = OpenRunArchive(path);
      _multiWindow.WorkspaceService.AddControl("Протоколы проверок", browser, TypeWindow.Files, "RunProtocolsBrowser");
    }

    private async Task OpenRunArchive(string archivePath)
    {
      var owner = Application.Current?.MainWindow;
      var previousEffect = owner?.Effect;
      ProgressWindow? progressWindow = null;
      try
      {
        progressWindow = new ProgressWindow
        {
          Owner = owner,
          WindowStartupLocation = owner == null
            ? WindowStartupLocation.CenterScreen
            : WindowStartupLocation.CenterOwner,
        };
        progressWindow.Configure(
          "Открытие архива запуска",
          "Расшифровка и загрузка данных",
          $"Открываем файл: {Path.GetFileName(archivePath)}");
        if (owner != null) owner.Effect = new BlurEffect { Radius = 8 };
        progressWindow.Show();
        await WaitForProgressWindowAsync(progressWindow);

        string fullPath = Path.GetFullPath(archivePath);
        var archive = await Task.Run(() => ExecutionProtocolHistoryService.ReadRunArchive(fullPath));
        bool debugEnabled = DebugAccessConfig.IsDebugEnabled;
        var messages = await Task.Run(() =>
        {
          if (ExecutionProtocolDiagnosticFormatter.TryRestoreMessages(archive.ExecutionProtocolText, debugEnabled, out var restored))
            return restored;
          return ExecutionProtocolDiagnosticFormatter.RestoreLegacyMessages(archive.ExecutionProtocolText, debugEnabled);
        });

        var viewer = new RunArchiveViewerControl(archive, messages);
        viewer.ExportPdfRequested += text =>
          new UI.Services.ProtocolManager.PdfProtocolGenerator().ExportProtocolToPdf(
            Path.GetFileName(fullPath), text);
        _multiWindow.WorkspaceService.AddControl(
          Path.GetFileName(fullPath),
          viewer,
          TypeWindow.Files,
          fullPath);
        LastDirectoryService.RememberFile(fullPath);
        await Dispatcher.Yield(DispatcherPriority.ContextIdle);
      }
      catch (Exception ex)
      {
        LogException($"Ошибка открытия архива запуска {archivePath}", ex);
        Message.MessageBoxCustom.Show(
          $"Не удалось открыть архив запуска: {ex.Message}",
          "Открытие архива запуска",
          MessageBoxButton.OK,
          MessageBoxImage.Error);
      }
      finally
      {
        progressWindow?.Close();
        if (owner != null) owner.Effect = previousEffect;
      }
    }

    private async Task OpenLinkedResultProtocol(string resultProtocolPath)
    {
      var owner = Application.Current?.MainWindow;
      var previousEffect = owner?.Effect;
      ProgressWindow? progressWindow = null;
      try
      {
        progressWindow = new ProgressWindow
        {
          Owner = owner,
          WindowStartupLocation = owner == null
            ? WindowStartupLocation.CenterScreen
            : WindowStartupLocation.CenterOwner,
        };
        progressWindow.Configure(
          "Открытие протокола",
          "Загрузка данных",
          $"Открываем файл: {Path.GetFileName(resultProtocolPath)}");
        if (owner != null) owner.Effect = new BlurEffect { Radius = 8 };
        progressWindow.Show();
        await WaitForProgressWindowAsync(progressWindow);

        string fullResultPath = Path.GetFullPath(resultProtocolPath);
        string resultExtension = Path.GetExtension(fullResultPath);
        string traceExtension = string.Equals(
          resultExtension,
          ProtocolFileExtensions.LegacyResult,
          StringComparison.OrdinalIgnoreCase)
          ? ProtocolFileExtensions.LegacyTrace
          : ProtocolFileExtensions.Trace;
        string executionProtocolPath = Path.ChangeExtension(fullResultPath, traceExtension);

        bool hasExecutionProtocol = File.Exists(executionProtocolPath);
        bool debugEnabled = DebugAccessConfig.IsDebugEnabled;
        var protocolTexts = await Task.Run(() =>
        {
          string result = ReadSavedProtocolText(fullResultPath);
          string trace = hasExecutionProtocol
            ? ReadSavedProtocolText(executionProtocolPath)
            : string.Empty;
          IReadOnlyList<ShowMessageModel> messages;
          if (hasExecutionProtocol &&
              ExecutionProtocolDiagnosticFormatter.TryRestoreMessages(trace, debugEnabled, out var restored))
          {
            messages = restored;
          }
          else
          {
            messages = hasExecutionProtocol
              ? ExecutionProtocolDiagnosticFormatter.RestoreLegacyMessages(trace, debugEnabled)
              : new[] { new ShowMessageModel($"Связанный протокол выполнения не найден:\n{executionProtocolPath}") };
          }

          return (Result: result, Messages: messages);
        });
        string resultProtocolText = protocolTexts.Result;
        var viewer = new SavedProtocolPairUI(protocolTexts.Messages, resultProtocolText);
        if (hasExecutionProtocol)
          viewer.SetExecutionProtocolFilePath(executionProtocolPath);
        viewer.ExportPdfRequested += text =>
          new UI.Services.ProtocolManager.PdfProtocolGenerator().ExportProtocolToPdf(
            Path.GetFileName(fullResultPath), text);
        _multiWindow.WorkspaceService.AddControl(
          Path.GetFileName(fullResultPath),
          viewer,
          TypeWindow.Files,
          fullResultPath);
        LastDirectoryService.RememberFile(fullResultPath);
        await Dispatcher.Yield(DispatcherPriority.ContextIdle);
      }
      catch (Exception ex)
      {
        LogException($"Ошибка открытия связанного итогового протокола {resultProtocolPath}", ex);
        Message.MessageBoxCustom.Show(
          $"Не удалось открыть итоговый протокол: {ex.Message}",
          "Открытие протокола",
          MessageBoxButton.OK,
          MessageBoxImage.Error);
      }
      finally
      {
        progressWindow?.Close();
        if (owner != null) owner.Effect = previousEffect;
      }
    }

    private static string ReadSavedProtocolText(string filePath)
    {
      var (text, _) = UI.Services.EncodingService.ReadFile(
        filePath, Encoding.UTF8, FileEncryptionManager.IsFileEncrypted(filePath));

      return text
        .Replace("\r\n", "\n")
        .Replace('\r', '\n');
    }

    private string? ConvertOpkToOpkwForOpen(string inputFilePath)
    {
      var outputDirectory = Path.GetDirectoryName(Path.GetFullPath(inputFilePath));
      if (string.IsNullOrWhiteSpace(outputDirectory))
      {
        Message.MessageBoxCustom.Show(
          "Не удалось определить папку для сохранения OPKW-файла.",
          "Открытие OPK",
          MessageBoxButton.OK,
          MessageBoxImage.Error);
        return null;
      }

      var result = _opkToOpkwConverter.Convert(inputFilePath, outputDirectory);
      if (!result.Success || string.IsNullOrWhiteSpace(result.OutputPath))
      {
        Message.MessageBoxCustom.Show(
          result.ErrorMessage ?? "Не удалось преобразовать OPK в OPKW.",
          "Открытие OPK",
          MessageBoxButton.OK,
          MessageBoxImage.Error);
        return null;
      }

      return result.OutputPath;
    }

    /// <summary>
    /// Создаёт новый файл в редакторе.
    /// </summary>
    public void CreateNewFileAsync()
    {
      if (_isLockedProvider())
      {
        Message.MessageBoxCustom.Show("В данный момент идёт работа с аппаратурой! Пожалуйста завершите выполнение!", "Ошибка!", MessageBoxButton.OK);
      }
      else
      {
        _multiWindow.EditorDocumentService.CreateNewFile();
      }
    }

    /// <summary>
    /// Запускает пакетную конвертацию OPK-файлов в PK.
    /// </summary>
    public void ConvertOpkToPk()
    {
      if (_isLockedProvider())
      {
        Message.MessageBoxCustom.Show("В данный момент идёт работа с аппаратурой! Пожалуйста завершите выполнение!", "Ошибка!", MessageBoxButton.OK);
        return;
      }

      var dialog = new OpkToPkConversionWindow
      {
        Owner = _mainWindow,
      };

      try
      {
        _mainWindow.Effect = new BlurEffect { Radius = 8 };
        if (dialog.ShowDialog() != true)
        {
          return;
        }
      }
      finally
      {
        _mainWindow.Effect = null;
      }

      var results = dialog.SelectedFiles
        .Select(path => _opkToPkConverter.Convert(path, dialog.OutputDirectory))
        .ToList();

      foreach (var result in results.Where(item => item.Success && !string.IsNullOrWhiteSpace(item.OutputPath)))
      {
        _multiWindow.EditorDocumentService.OpenFile(result.OutputPath!);
      }

      ShowOpkToPkSummary(results);
    }

    /// <summary>
    /// Запускает пакетную конвертацию OPK-файлов в OPKW.
    /// </summary>
    public void ConvertOpkToOpkw()
    {
      if (_isLockedProvider())
      {
        Message.MessageBoxCustom.Show("В данный момент идёт работа с аппаратурой! Пожалуйста завершите выполнение!", "Ошибка!", MessageBoxButton.OK);
        return;
      }

      var dialog = new OpkToPkConversionWindow("OPKW")
      {
        Owner = _mainWindow,
      };

      try
      {
        _mainWindow.Effect = new BlurEffect { Radius = 8 };
        if (dialog.ShowDialog() != true)
        {
          return;
        }
      }
      finally
      {
        _mainWindow.Effect = null;
      }

      var results = dialog.SelectedFiles
        .Select(path => _opkToOpkwConverter.Convert(path, dialog.OutputDirectory))
        .ToList();

      foreach (var result in results.Where(item => item.Success && !string.IsNullOrWhiteSpace(item.OutputPath)))
      {
        _multiWindow.EditorDocumentService.OpenFile(result.OutputPath!);
      }

      ShowOpkToOpkwSummary(results);
    }

    /// <summary>
    /// Запускает конвертацию старого APK-архива в новый APKW-архив.
    /// </summary>
    public async Task ConvertApkToApkwAsync()
    {
      if (_isLockedProvider())
      {
        Message.MessageBoxCustom.Show("В данный момент идёт работа с аппаратурой! Пожалуйста завершите выполнение!", "Ошибка!", MessageBoxButton.OK);
        return;
      }

      var dialog = new ApkToApkwConversionWindow
      {
        Owner = _mainWindow,
      };

      try
      {
        _mainWindow.Effect = new BlurEffect { Radius = 8 };
        if (dialog.ShowDialog() != true)
        {
          return;
        }
      }
      finally
      {
        _mainWindow.Effect = null;
      }

      await ConvertAndOpenArchiveAsync(dialog.InputFilePath);
    }

    private async Task ConvertAndOpenArchiveAsync(string inputFilePath)
    {
      var result = await RunApkToApkwConversionAsync(inputFilePath);
      if (!result.Success)
      {
        await ShowApkToApkwFailureAsync(result);
        return;
      }

      if (!string.IsNullOrWhiteSpace(result.CreatedArchivePath))
      {
        await OpenArchiveControlAndArchiveAsync(result.CreatedArchivePath);
      }

      ShowApkToApkwSummary(result);
    }

    /// <summary>
    /// Запускает конвертацию нового APKW-архива в legacy-комплект APK + OPK.
    /// </summary>
    public async void ConvertApkwToApk()
    {
      if (_isLockedProvider())
      {
        Message.MessageBoxCustom.Show("В данный момент идёт работа с аппаратурой! Пожалуйста завершите выполнение!", "Ошибка!", MessageBoxButton.OK);
        return;
      }

      var dialog = new ApkwToApkConversionWindow
      {
        Owner = _mainWindow,
      };

      try
      {
        _mainWindow.Effect = new BlurEffect { Radius = 8 };
        if (dialog.ShowDialog() != true)
        {
          return;
        }
      }
      finally
      {
        _mainWindow.Effect = null;
      }

      var result = await RunApkwToApkConversionAsync(dialog.InputFilePath, dialog.OutputDirectory);
      if (!result.Success)
      {
        ShowApkwToApkFailure(result);
        return;
      }

      ShowApkwToApkSummary(result);
    }

    /// <summary>
    /// Открывает интерфейс работы с архивами.
    /// </summary>
    public async Task OpenArchiveFromDialogAsync()
    {
      if (_isLockedProvider())
      {
        OpenArchive();
        return;
      }

      if (_multiWindow.GetActiveWorkspaceControl() is not ArchiveControl)
      {
        OpenArchive();
      }

      var dialog = new OpenFileDialog
      {
        Title = "Открыть архив",
        Filter = "Архивы АСК (*.apkw;*.apk)|*.apkw;*.apk|Архивы APKW (*.apkw)|*.apkw|Архивы APK (*.apk)|*.apk",
        CheckFileExists = true,
        Multiselect = false,
      };

      if (dialog.ShowDialog(_mainWindow) != true)
      {
        return;
      }

      await OpenSelectedArchiveAsync(dialog.FileName);
    }

    private async Task OpenSelectedArchiveAsync(string archivePath)
    {
      if (_isLockedProvider())
      {
        OpenArchive();
        return;
      }

      var extension = Path.GetExtension(archivePath);
      if (string.Equals(extension, ".apk", StringComparison.OrdinalIgnoreCase))
      {
        await ConvertAndOpenArchiveAsync(archivePath);
      }
      else if (string.Equals(extension, ".apkw", StringComparison.OrdinalIgnoreCase))
      {
        await OpenArchiveControlAndArchiveAsync(archivePath);
      }
      else
      {
        Message.MessageBoxCustom.Show(
          "Выберите архив в формате APK или APKW.",
          "Открыть архив",
          MessageBoxButton.OK,
          MessageBoxImage.Warning);
      }
    }

    /// <summary>
    /// Открывает рабочую вкладку архивов без выбора файла.
    /// </summary>
    public void OpenArchive()
    {
      if (_isLockedProvider())
      {
        Message.MessageBoxCustom.Show("В данный момент идёт работа с аппаратурой! Пожалуйста завершите выполнение!", "Ошибка!", MessageBoxButton.OK);
      }
      else
      {
        _multiWindow.WorkspaceService.AddControl("Архив", CreateArchiveControl(), TypeWindow.Files);
      }
    }

    /// <summary>
    /// Инициирует создание нового архива в активном окне архивов.
    /// </summary>
    /// <remarks>
    /// Метод работает только если активный элемент рабочей области — <see cref="ArchiveControl"/>.
    /// Если приложение заблокировано — операция не выполняется.
    /// </remarks>
    public void CreateArchive()
    {
      if (_isLockedProvider())
      {
        Message.MessageBoxCustom.Show("В данный момент идёт работа с аппаратурой! Пожалуйста завершите выполнение!", "Ошибка!", MessageBoxButton.OK);
        return;
      }
      if (_multiWindow.GetActiveWorkspaceControl() is ArchiveControl archive == false)
      {
        OpenArchive();
      }
      if (_multiWindow.GetActiveWorkspaceControl() is ArchiveControl archiveControl)
      {
        try
        {
          ArchiveOperationServices.Current.EnsureCanEditArchives(ArchiveOperationKind.CreateArchive);
        }
        catch (UnauthorizedAccessException ex)
        {
          Message.MessageBoxCustom.Show(ex.Message, "Доступ запрещён", MessageBoxButton.OK);
          return;
        }

        archiveControl.ShowCreateArchiveDialog();
      }
    }

    /// <summary>
    /// Запускает процесс скачивания всех архивов на диск через UI.
    /// </summary>
    /// <remarks>
    /// Открывает диалог выбора папки и выполняет экспорт архивов.
    /// Если приложение заблокировано — операция не выполняется.
    /// </remarks>
    public void DownloadArchives()
    {
      if (_isLockedProvider())
      {
        Message.MessageBoxCustom.Show("В данный момент идёт работа с аппаратурой! Пожалуйста завершите выполнение!", "Ошибка!", MessageBoxButton.OK);
        return;
      }

      ArchiveTransferUiService.DownloadArchives();
    }

    /// <summary>
    /// Запускает процесс загрузки архива в систему через UI.
    /// </summary>
    /// <remarks>
    /// Открывает диалог выбора файла и выполняет импорт архива.
    /// Если приложение заблокировано — операция не выполняется.
    /// </remarks>
    public void UploadArchive()
    {
      if (_multiWindow.GetActiveWorkspaceControl() is ArchiveControl archive == false)
      {
        OpenArchive();
      }
      if (_isLockedProvider())
      {
        Message.MessageBoxCustom.Show("В данный момент идёт работа с аппаратурой! Пожалуйста завершите выполнение!", "Ошибка!", MessageBoxButton.OK);
        return;
      }

      ArchiveTransferUiService.UploadArchive();
    }

    /// <summary>
    /// Сохраняет текущий файл.
    /// </summary>
    public void SaveFileAsync()
    {
      _multiWindow.EditorDocumentService.SaveFile();
    }

    /// <summary>
    /// Сохраняет текущий файл под другим именем.
    /// </summary>
    public void SaveFileAsAsync()
    {
      _multiWindow.EditorDocumentService.SaveFileAs();
    }

    /// <summary>
    /// Отправляет текущий файл на печать.
    /// </summary>
    public void PrintFileAsync()
    {
      _multiWindow.EditorDocumentService.PrintFile();
    }

    /// <summary>
    /// Закрывает приложение.
    /// </summary>
    public void ExitApplicationAsync()
    {
      _mainWindow.Close();
    }

    /// <summary>
    /// Открывает единый контрол выбора уже открытых файлов для сравнения.
    /// </summary>
    public void CompareFileAsync()
    {
      var openTextEditors = _multiWindow.GetOpenTextEditors();
      if (openTextEditors.Count <= 1)
      {
        return;
      }

      _multiWindow.WorkspaceService.AddControl(
        "Сравнение файлов",
        new FileCompareSelectionControl(() => _multiWindow.GetOpenTextEditors()),
        TypeWindow.Files);
    }

    private static void ShowOpkToPkSummary(IReadOnlyCollection<ConversionResult> results)
    {
      if (results.Count == 0)
      {
        return;
      }

      var successCount = results.Count(result => result.Success);
      var failedResults = results.Where(result => !result.Success).ToList();

      var summaryLines = new List<string>
      {
        $"Успешно: {successCount}",
        $"С ошибками: {failedResults.Count}",
      };

      var createdFiles = results
        .Where(result => result.Success && !string.IsNullOrWhiteSpace(result.OutputPath))
        .Select(result => $"  {Path.GetFileName(result.OutputPath)}")
        .Take(10)
        .ToList();

      if (createdFiles.Count > 0)
      {
        summaryLines.Add(string.Empty);
        summaryLines.Add("Созданы файлы:");
        summaryLines.AddRange(createdFiles);
      }

      if (failedResults.Count > 0)
      {
        summaryLines.Add(string.Empty);
        summaryLines.Add("Ошибки:");
        summaryLines.AddRange(failedResults
          .Take(10)
          .Select(result => $"  {Path.GetFileName(result.InputPath)}: {result.ErrorMessage}"));
      }

      var icon = successCount == 0
        ? MessageBoxImage.Error
        : failedResults.Count == 0
          ? MessageBoxImage.Information
          : MessageBoxImage.Warning;

      Message.MessageBoxCustom.Show(
        string.Join(Environment.NewLine, summaryLines),
        "Конвертация OPK в PK",
        MessageBoxButton.OK,
        icon);
    }

    private static void ShowOpkToOpkwSummary(IReadOnlyCollection<OpkToOpkwConversionResult> results)
    {
      if (results.Count == 0)
      {
        return;
      }

      var successCount = results.Count(result => result.Success);
      var failedResults = results.Where(result => !result.Success).ToList();

      var summaryLines = new List<string>
      {
        $"Успешно: {successCount}",
        $"С ошибками: {failedResults.Count}",
      };

      var createdFiles = results
        .Where(result => result.Success && !string.IsNullOrWhiteSpace(result.OutputPath))
        .Select(result => $"  {Path.GetFileName(result.OutputPath)}")
        .Take(10)
        .ToList();

      if (createdFiles.Count > 0)
      {
        summaryLines.Add(string.Empty);
        summaryLines.Add("Созданы файлы:");
        summaryLines.AddRange(createdFiles);
      }

      if (failedResults.Count > 0)
      {
        summaryLines.Add(string.Empty);
        summaryLines.Add("Ошибки:");
        summaryLines.AddRange(failedResults
          .Take(10)
          .Select(result => $"  {Path.GetFileName(result.InputPath)}: {result.ErrorMessage}"));
      }

      var icon = successCount == 0
        ? MessageBoxImage.Error
        : failedResults.Count == 0
          ? MessageBoxImage.Information
          : MessageBoxImage.Warning;

      Message.MessageBoxCustom.Show(
        string.Join(Environment.NewLine, summaryLines),
        "Конвертация OPK в OPKW",
        MessageBoxButton.OK,
        icon);
    }

    private async Task<ApkToApkwConversionResult> RunApkToApkwConversionAsync(string inputFilePath)
    {
      var owner = Application.Current?.MainWindow;
      var previousEffect = owner?.Effect;
      ProgressWindow? progressWindow = null;

      try
      {
        progressWindow = new ProgressWindow
        {
          Owner = owner,
          WindowStartupLocation = owner == null
            ? WindowStartupLocation.CenterScreen
            : WindowStartupLocation.CenterOwner,
        };

        progressWindow.Configure(
          "Конвертация APK в APKW",
          "Подготовка конвертации",
          "Проверяем архив, собираем список записей и готовим промежуточные файлы.");

        if (owner != null)
        {
          owner.Effect = new BlurEffect { Radius = 8 };
        }

        progressWindow.Show();
        await WaitForProgressWindowAsync(progressWindow);

        var progress = new Progress<ApkToApkwProgressInfo>(info =>
        {
          progressWindow.SetProgress(info.Percent);

          var status = info.TotalEntries > 0
            ? $"{info.Stage} ({System.Math.Min(info.ProcessedEntries, info.TotalEntries)}/{info.TotalEntries})"
            : info.Stage;

          progressWindow.SetStage(status, info.Hint);
        });

        return await _apkToApkwConverter.ConvertAsync(inputFilePath, progress);
      }
      finally
      {
        progressWindow?.Close();

        if (owner != null)
        {
          owner.Effect = previousEffect;
        }
      }
    }

    private async Task<ApkwToApkLegacyExportResult> RunApkwToApkConversionAsync(string inputFilePath, string outputDirectory)
    {
      var owner = Application.Current?.MainWindow;
      var previousEffect = owner?.Effect;
      ProgressWindow? progressWindow = null;

      try
      {
        progressWindow = new ProgressWindow
        {
          Owner = owner,
          WindowStartupLocation = owner == null
            ? WindowStartupLocation.CenterScreen
            : WindowStartupLocation.CenterOwner,
        };

        progressWindow.Configure(
          "Конвертация APKW в APK",
          "Подготовка конвертации",
          "Проверяем архив, извлекаем OPKW-файлы и готовим legacy-комплект.");

        if (owner != null)
        {
          owner.Effect = new BlurEffect { Radius = 8 };
        }

        progressWindow.Show();
        await WaitForProgressWindowAsync(progressWindow);

        var progress = new Progress<ApkwToApkLegacyExportProgress>(info =>
        {
          progressWindow.SetProgress(info.Percent);

          var status = info.TotalEntries > 0
            ? $"{info.Stage} ({System.Math.Min(info.ProcessedEntries, info.TotalEntries)}/{info.TotalEntries})"
            : info.Stage;

          progressWindow.SetStage(status, info.Hint);
        });

        return await _apkwToApkExporter.ExportAsync(inputFilePath, outputDirectory, progress);
      }
      finally
      {
        progressWindow?.Close();

        if (owner != null)
        {
          owner.Effect = previousEffect;
        }
      }
    }

    private static async Task WaitForProgressWindowAsync(ProgressWindow progressWindow)
    {
      await progressWindow.Dispatcher.InvokeAsync(
        progressWindow.UpdateLayout,
        DispatcherPriority.Background);

      await progressWindow.Dispatcher.InvokeAsync(
        progressWindow.UpdateLayout,
        DispatcherPriority.Render);

      await progressWindow.Dispatcher.InvokeAsync(
        () => { },
        DispatcherPriority.ContextIdle);
    }

    internal Func<string, string, Task>? TranslateReviewProgramAsync { get; set; }
    internal Func<string, string, string, bool, bool, Task>? RunArchivedProgramAsync { get; set; }

    private ArchiveControl CreateArchiveControl() => new()
    {
      TranslateReviewProgramAsync = TranslateReviewProgramAsync,
      RunArchivedProgramAsync = RunArchivedProgramAsync,
    };

    private async Task OpenArchiveControlAndArchiveAsync(string archivePath)
    {
      if (_multiWindow.GetActiveWorkspaceControl() is not ArchiveControl archiveControl)
      {
        _multiWindow.WorkspaceService.AddControl("Архив", CreateArchiveControl(), TypeWindow.Files);
        archiveControl = _multiWindow.GetActiveWorkspaceControl() as ArchiveControl;
      }

      if (archiveControl == null)
      {
        return;
      }

      if (File.Exists(archivePath))
      {
        await archiveControl.OpenArchivePathAsync(archivePath);
        return;
      }

      if (Directory.Exists(archivePath))
      {
        await archiveControl.OpenReviewArchivePathAsync(archivePath);
      }
    }

    private static void ShowApkToApkwSummary(ApkToApkwConversionResult result)
    {
      var summaryLines = new List<string>
      {
        $"Создан архив: {Path.GetFileName(result.CreatedArchivePath)}",
        $"Записей перенесено: {result.EntriesCount}",
      };

      Message.MessageBoxCustom.Show(
        string.Join(Environment.NewLine, summaryLines),
        "Конвертация APK в APKW",
        MessageBoxButton.OK,
        MessageBoxImage.Information);
    }

    private static void ShowApkwToApkSummary(ApkwToApkLegacyExportResult result)
    {
      var summaryLines = new List<string>
      {
        $"Создан APK: {Path.GetFileName(result.OutputApkPath)}",
        $"Создано OPK-файлов: {result.EntriesCount}",
        $"Папка: {result.OutputDirectory}",
      };

      Message.MessageBoxCustom.Show(
        string.Join(Environment.NewLine, summaryLines),
        "Конвертация APKW в APK",
        MessageBoxButton.OK,
        MessageBoxImage.Information);
    }

    private static void ShowApkwToApkFailure(ApkwToApkLegacyExportResult result)
    {
      Message.MessageBoxCustom.Show(
        result.ErrorMessage ?? "Не удалось выполнить конвертацию APKW в APK.",
        "Конвертация APKW в APK",
        MessageBoxButton.OK,
        MessageBoxImage.Error);
    }

    private async Task ShowApkToApkwFailureAsync(ApkToApkwConversionResult result)
    {
      var message = result.ErrorMessage ?? "Не удалось выполнить конвертацию APK в APKW.";
      var hasIntermediateDirectory = !string.IsNullOrWhiteSpace(result.IntermediateDirectoryPath)
        && Directory.Exists(result.IntermediateDirectoryPath);

      if (hasIntermediateDirectory)
      {
        await OpenArchiveControlAndArchiveAsync(result.IntermediateDirectoryPath!);
      }

      if (hasIntermediateDirectory)
      {
        message += Environment.NewLine
          + Environment.NewLine
          + "Архив на проверке открыт во вкладке архивов.";

        message += Environment.NewLine
          + Environment.NewLine
          + $"Открыть эту папку в проводнике?{Environment.NewLine}{result.IntermediateDirectoryPath}";
      }

      var dialogResult = Message.MessageBoxCustom.Show(
        message,
        "Конвертация APK в APKW",
        hasIntermediateDirectory ? MessageBoxButton.YesNo : MessageBoxButton.OK,
        MessageBoxImage.Error);

      if (dialogResult == MessageBoxResult.Yes && hasIntermediateDirectory)
      {
        Process.Start(new ProcessStartInfo
        {
          FileName = "explorer.exe",
          Arguments = $"\"{result.IntermediateDirectoryPath}\"",
          UseShellExecute = true
        });
      }
    }

    /// <summary>
    /// Создает новый файл трансляции (.opkw) в редакторе.
    /// </summary>
    public ITextEditorView CreateTranslationFileAsync(string parentFilePath)
    {
      if (_isLockedProvider())
      {
        Message.MessageBoxCustom.Show("В данный момент идёт работа с аппаратурой! Пожалуйста завершите выполнение!", "Ошибка!", MessageBoxButton.OK, image: MessageBoxImage.Error);
        return null;
      }
      else
      {
        return _multiWindow.TranslationService.CreateTranslationFile(parentFilePath);
      }
    }
    internal void OpenFolder() => _multiWindow.EditorDocumentService.OpenFolder();

  }
}
