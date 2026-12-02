using Ask.Core.Services.Config.AppSettings;
using Ask.Core.Services.Protocols;
using Ask.Core.Shared.DTO.Protocol;
using Ask.Core.Shared.Metadata.Enums.FileEnums;
using Ask.UI.Controls.ProtocolNew;
using Ask.UI.Controls.TextEditorControl;
using Ask.UI.ThirdParty.Docking.Integration.ExecutionWorkspace;
using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace Ask.UI.Features.ProtocolNew.Archive;

/// <summary>Показывает содержимое одного архива запуска в отдельной AvalonDock-области.</summary>
public partial class RunArchiveViewerControl : UserControl
{
  public event Action<string>? ExportPdfRequested;

  private readonly string _layoutPath = BuildLayoutPath();
  private readonly bool _showingProgram;
  private Window? _hostWindow;
  private bool _layoutInitialized;

  public RunArchiveViewerControl(
    ExecutionRunArchiveContent archive,
    IReadOnlyList<ShowMessageModel> executionMessages)
  {
    InitializeComponent();
    _showingProgram = archive.ControlProgramText != null;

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

    UserControl protocols = string.IsNullOrWhiteSpace(archive.InspectionProtocolText)
      ? new SavedExecutionProtocolUI(executionMessages)
      : new SavedProtocolPairUI(executionMessages, archive.InspectionProtocolText);
    if (protocols is SavedProtocolPairUI protocolPair)
      protocolPair.ExportPdfRequested += text => ExportPdfRequested?.Invoke(text);
    ArchiveWorkspace.SetContent(ExecutionWorkspacePane.Result, protocols);
    ArchiveWorkspace.SetTitle(ExecutionWorkspacePane.Result, "Протоколы запуска");

    ArchiveWorkspace.HidePane(ExecutionWorkspacePane.Errors);
    ArchiveWorkspace.HidePane(ExecutionWorkspacePane.Equipment);
    ArchiveWorkspace.HidePane(ExecutionWorkspacePane.Translation);
    ArchiveWorkspace.HidePane(ExecutionWorkspacePane.Source);

    Loaded += OnLoaded;
    Unloaded += OnUnloaded;
  }

  private void OnLoaded(object sender, RoutedEventArgs e)
  {
    if (!_layoutInitialized)
    {
      ArchiveWorkspace.TryRestoreLayout(_layoutPath);
      ArchiveWorkspace.SetTitle(ExecutionWorkspacePane.Protocol, _showingProgram ? "Программа контроля" : "Данные запуска");
      ArchiveWorkspace.SetTitle(ExecutionWorkspacePane.Result, "Протоколы запуска");
      ArchiveWorkspace.HidePane(ExecutionWorkspacePane.Errors);
      ArchiveWorkspace.HidePane(ExecutionWorkspacePane.Equipment);
      ArchiveWorkspace.HidePane(ExecutionWorkspacePane.Translation);
      ArchiveWorkspace.HidePane(ExecutionWorkspacePane.Source);
      ArchiveWorkspace.ShowPane(ExecutionWorkspacePane.Protocol, activate: false);
      ArchiveWorkspace.ShowPane(ExecutionWorkspacePane.Result);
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
      "run-archive-viewer",
      $"{role}.avalondock.json");
  }

  private static string FormatMetadataAndParameters(string metadataJson, string? parameters)
  {
    if (string.IsNullOrWhiteSpace(parameters))
      return metadataJson;

    return $"{metadataJson}{Environment.NewLine}{Environment.NewLine}Параметры выполнения:{Environment.NewLine}{parameters}";
  }
}
