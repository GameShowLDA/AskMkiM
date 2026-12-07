using Ask.Core.Services.Config.AppSettings;
using Ask.Core.Services.Protocols;
using Ask.Core.Shared.DTO.Protocol;
using Ask.Core.Shared.Metadata.Enums.FileEnums;
using Ask.UI.Controls.ProtocolNew;
using Ask.UI.Controls.TextEditorControl;
using Ask.UI.ThirdParty.Docking.Integration.ExecutionWorkspace;
using System.ComponentModel;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;

namespace Ask.UI.Features.ProtocolNew.Archive;

/// <summary>Показывает содержимое одного архива запуска в отдельной AvalonDock-области.</summary>
public partial class RunArchiveViewerControl : UserControl
{
  public event Action<string>? ExportPdfRequested;

  private readonly string _layoutPath = BuildLayoutPath();
  private readonly bool _showingProgram;
  private readonly bool _hasInspectionProtocol;
  private Window? _hostWindow;
  private bool _layoutInitialized;

  public RunArchiveViewerControl(
    ExecutionRunArchiveContent archive,
    IReadOnlyList<ShowMessageModel> executionMessages)
  {
    InitializeComponent();
    _showingProgram = archive.ControlProgramText != null;
    _hasInspectionProtocol = !string.IsNullOrWhiteSpace(archive.InspectionProtocolText);

    var leftEditor = new TextEditorUI(archive.ControlProgramText == null ? FileType.None : FileType.OPK)
    {
      IsReadOnly = true,
      WordWrap = archive.ControlProgramText == null
    };
    leftEditor.Text = archive.ControlProgramText
      ?? FormatMetadataAndParameters(archive.MetadataJson, archive.InputParametersText);

    ArchiveWorkspace.SetContent(ExecutionWorkspacePane.Protocol, leftEditor);
    ArchiveWorkspace.SetTitle(
      ExecutionWorkspacePane.Protocol,
      archive.ControlProgramText == null ? "Данные запуска" : "Программа контроля");

    ArchiveWorkspace.SetContent(
      ExecutionWorkspacePane.Equipment,
      new SavedExecutionProtocolUI(executionMessages));
    ArchiveWorkspace.SetTitle(ExecutionWorkspacePane.Equipment, "Протокол выполнения");
    if (_hasInspectionProtocol)
    {
      var inspectionProtocol = new SavedArchiveInspectionProtocolUI(archive.InspectionProtocolText);
      inspectionProtocol.ExportPdfRequested += text => ExportPdfRequested?.Invoke(text);
      ArchiveWorkspace.SetContent(ExecutionWorkspacePane.Translation, inspectionProtocol);
      ArchiveWorkspace.SetTitle(ExecutionWorkspacePane.Translation, "Итоговый протокол");
    }

    ArchiveWorkspace.HidePane(ExecutionWorkspacePane.Errors);
    ArchiveWorkspace.HidePane(ExecutionWorkspacePane.Source);
    ArchiveWorkspace.HidePane(ExecutionWorkspacePane.Result);
    if (!_hasInspectionProtocol)
      ArchiveWorkspace.HidePane(ExecutionWorkspacePane.Translation);

    Loaded += OnLoaded;
    Unloaded += OnUnloaded;
  }

  private void OnLoaded(object sender, RoutedEventArgs e)
  {
    if (!_layoutInitialized)
    {
      ArchiveWorkspace.TryRestoreLayout(_layoutPath);
      ArchiveWorkspace.SetTitle(ExecutionWorkspacePane.Protocol, _showingProgram ? "Программа контроля" : "Данные запуска");
      ArchiveWorkspace.SetTitle(ExecutionWorkspacePane.Equipment, "Протокол выполнения");
      if (ArchiveWorkspace.IsPaneVisible(ExecutionWorkspacePane.Translation))
        ArchiveWorkspace.SetTitle(ExecutionWorkspacePane.Translation, "Итоговый протокол");
      ArchiveWorkspace.HidePane(ExecutionWorkspacePane.Errors);
      ArchiveWorkspace.HidePane(ExecutionWorkspacePane.Source);
      ArchiveWorkspace.HidePane(ExecutionWorkspacePane.Result);
      if (_hasInspectionProtocol)
        ArchiveWorkspace.ShowPane(ExecutionWorkspacePane.Translation, activate: false);
      else
        ArchiveWorkspace.HidePane(ExecutionWorkspacePane.Translation);
      ArchiveWorkspace.ShowPane(ExecutionWorkspacePane.Protocol, activate: false);
      ArchiveWorkspace.ShowPane(ExecutionWorkspacePane.Equipment);
      _layoutInitialized = true;
    }

    var window = Window.GetWindow(this);
    if (_hostWindow == window)
      return;

    DetachHostWindow();
    _hostWindow = window;
    if (_hostWindow != null)
      _hostWindow.Closing += OnHostWindowClosing;
  }

  private void OnUnloaded(object sender, RoutedEventArgs e)
  {
    SaveLayout();
    DetachHostWindow();
  }

  private void OnHostWindowClosing(object? sender, CancelEventArgs e) => SaveLayout();

  private void SaveLayout()
  {
    try
    {
      ArchiveWorkspace.SaveLayout(_layoutPath);
    }
    catch (Exception exception)
    {
      Ask.LogLib.LoggerUtility.LogException("Не удалось сохранить раскладку просмотрщика архивов запусков.", exception);
    }
  }

  private void DetachHostWindow()
  {
    if (_hostWindow != null)
      _hostWindow.Closing -= OnHostWindowClosing;
    _hostWindow = null;
  }

  private static string BuildLayoutPath()
  {
    string role = RoleAuthorizationConfig.CurrentRole?.ToString() ?? "default";
    return Path.Combine(
      Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
      "AskMkiM",
      "run-archive-viewer-v2",
      $"{role}.avalondock.json");
  }

  private static string FormatMetadataAndParameters(string metadataJson, string? parameters)
  {
    using var document = JsonDocument.Parse(metadataJson);
    var metadata = document.RootElement;
    var output = new StringBuilder();

    string processName = ReadString(metadata, "ProcessName");
    AppendValue(output, "Запуск", string.IsNullOrWhiteSpace(processName) ? ReadString(metadata, "Name") : processName);
    AppendValue(output, "Тип проверки", TranslateCheckType(ReadString(metadata, "CheckType")));
    AppendValue(output, "Режим", ReadString(metadata, "Mode"));
    AppendValue(output, "Начало", FormatDate(ReadString(metadata, "StartedAt")));
    AppendValue(output, "Окончание", FormatDate(ReadString(metadata, "FinishedAt")));
    AppendValue(output, "Длительность", ReadString(metadata, "Duration"));
    AppendValue(output, "Результат", TranslateCompletionStatus(ReadString(metadata, "CompletionStatus")));

    string objectCode = ReadString(metadata, "ControlObjectCode");
    string objectName = ReadString(metadata, "ControlObjectName");
    string controlObject = string.Join(" — ", new[] { objectCode, objectName }.Where(value => !string.IsNullOrWhiteSpace(value)));
    AppendValue(output, "Объект контроля", controlObject);
    AppendValue(output, "Версия приложения", ReadString(metadata, "ApplicationVersion"));

    if (!string.IsNullOrWhiteSpace(parameters))
    {
      output.AppendLine();
      output.AppendLine("Параметры выполнения:");
      output.AppendLine(parameters.TrimEnd());
    }

    return output.ToString().TrimEnd();
  }

  private static string ReadString(JsonElement metadata, string propertyName) =>
    metadata.TryGetProperty(propertyName, out var property) && property.ValueKind == JsonValueKind.String
      ? property.GetString() ?? string.Empty
      : string.Empty;

  private static void AppendValue(StringBuilder output, string label, string value)
  {
    if (!string.IsNullOrWhiteSpace(value))
      output.AppendLine($"{label}: {value}");
  }

  private static string FormatDate(string value) =>
    DateTimeOffset.TryParse(value, out var date)
      ? date.ToLocalTime().ToString("dd.MM.yyyy HH:mm:ss")
      : value;

  private static string TranslateCheckType(string value) => value switch
  {
    "ControlProgram" => "Программа контроля",
    "SelfTest" => "Самоконтроль",
    "Metrology" => "Метрология",
    "Test" => "Тест",
    "None" => "Не указан",
    _ => value
  };

  private static string TranslateCompletionStatus(string value) => value switch
  {
    "Success" => "Успешно",
    "Interrupted" => "Прервано",
    _ => value
  };
}
