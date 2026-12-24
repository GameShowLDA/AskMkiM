using Ask.Core.Services.Config.AppSettings;
using Ask.Core.Shared.Metadata.Enums.RoleEnums;
using Ask.DataBase.Provider.Services;
using Ask.UI.ThirdParty.Docking.Integration.ExecutionWorkspace;
using System.ComponentModel;
using System.Windows;
using System.Windows.Threading;

namespace Ask.UI.Controls.ProtocolNew;

public partial class ProtocolUI
{
  private ExecutionWorkspaceControl? _dockedProtocolWorkspace;
  private RoleType? _dockedProtocolLayoutRole;
  private Window? _dockedProtocolLayoutHost;
  private bool _dockedProtocolLayoutReady;
  private bool _dockedProtocolSuspended;
  private bool _dockedProtocolClosed;
  private bool _inspectionProtocolVisible;

  /// <summary>
  /// Identifies an opt-in two-protocol workspace. Other protocol views retain their existing layout.
  /// The key is also used to keep system and module layouts separate for each role.
  /// </summary>
  public string? DockedProtocolWorkspaceKey { get; set; }

  private void InitializeDockedProtocolWorkspace()
  {
    if (_dockedProtocolClosed || string.IsNullOrWhiteSpace(DockedProtocolWorkspaceKey))
      return;

    if (_dockedProtocolWorkspace == null)
    {
      var workspace = new ExecutionWorkspaceControl(protocolsOnly: true);
      _dockedProtocolWorkspace = workspace;
      ProtocolArea.Children.Remove(ExecutionProtocolPanel);
      ProtocolArea.Children.Remove(InspectionProtocolPanel);
      InspectionProtocolPanel.Visibility = Visibility.Visible;
      InspectionProtocolSplitter.Visibility = Visibility.Collapsed;
      InspectionProtocolColumn.Width = new GridLength(0);
      ProtocolArea.Children.Add(workspace);
      workspace.SetContent(ExecutionWorkspacePane.Protocol, ExecutionProtocolPanel);
      workspace.SetContent(ExecutionWorkspacePane.Result, InspectionProtocolPanel);
      IsVisibleChanged += DockedProtocol_VisibilityChanged;
    }

    if (RestoreDockedProtocolLayoutIfNeeded())
      UpdateDockedInspectionProtocol(_inspectionProtocolVisible);

    _dockedProtocolSuspended = false;
    var host = Window.GetWindow(this);
    if (_dockedProtocolLayoutHost != host)
    {
      DetachDockedProtocolLayoutHost();
      _dockedProtocolLayoutHost = host;
      if (host != null)
        host.Closing += DockedProtocolHost_Closing;
    }

    Dispatcher.BeginInvoke(new Action(() =>
    {
      if (!_dockedProtocolClosed && IsLoaded && IsVisible)
        _dockedProtocolWorkspace?.SetFloatingWindowsVisible(true);
    }), DispatcherPriority.Loaded);
  }

  private bool RestoreDockedProtocolLayoutIfNeeded()
  {
    if (_dockedProtocolWorkspace == null)
      return false;

    var role = RoleAuthorizationConfig.CurrentRole;
    if (_dockedProtocolLayoutReady && _dockedProtocolLayoutRole == role)
      return false;

    if (_dockedProtocolLayoutReady && !_dockedProtocolSuspended)
      SaveDockedProtocolLayout();

    _dockedProtocolLayoutRole = role;
    _dockedProtocolLayoutReady = false;
    try
    {
      if (role.HasValue)
        new SelfControlProtocolLayoutPersistence(new UiLayoutStorage()).Restore(
          DockedProtocolWorkspaceKey!, role.Value, _dockedProtocolWorkspace);
      else
        _dockedProtocolWorkspace.ResetLayout();

      _dockedProtocolLayoutReady = true;
    }
    catch (Exception exception)
    {
      Ask.LogLib.LoggerUtility.LogException("Не удалось восстановить раскладку протоколов самоконтроля.", exception);
      _dockedProtocolWorkspace.ResetLayout();
    }

    // A saved pane can be hidden or floating, but the original controls must stay attached.
    _dockedProtocolWorkspace.SetContent(ExecutionWorkspacePane.Protocol, ExecutionProtocolPanel);
    _dockedProtocolWorkspace.SetContent(ExecutionWorkspacePane.Result, InspectionProtocolPanel);
    return true;
  }

  private void UpdateDockedInspectionProtocol(bool isVisible)
  {
    if (_dockedProtocolClosed || _dockedProtocolWorkspace == null)
      return;

    _dockedProtocolWorkspace.ShowPane(ExecutionWorkspacePane.Protocol, activate: false);
    if (isVisible)
      _dockedProtocolWorkspace.ShowPane(ExecutionWorkspacePane.Result);
    else
    {
      _dockedProtocolWorkspace.HidePane(ExecutionWorkspacePane.Result);
      _dockedProtocolWorkspace.ActivatePane(ExecutionWorkspacePane.Protocol);
    }

    InspectionProtocolManager.Visibility = isVisible ? Visibility.Visible : Visibility.Collapsed;
    UpdateDockedProtocolManagerLayout();
  }

  private void UpdateDockedProtocolManagerLayout()
  {
    // Floating panes and tabs do not share the old splitter's coordinate space.
    SetProtocolManagerColumnWidth(ExecutionProtocolManagerColumn, new GridLength(1, GridUnitType.Star));
    SetProtocolManagerColumnWidth(ProtocolManagerSplitterColumn, new GridLength(0));
    SetProtocolManagerColumnWidth(InspectionProtocolManagerColumn,
      _inspectionProtocolVisible ? new GridLength(1, GridUnitType.Star) : new GridLength(0));
  }

  private void DockedProtocol_VisibilityChanged(object sender, DependencyPropertyChangedEventArgs args)
  {
    if (_dockedProtocolClosed || _dockedProtocolWorkspace == null || !IsLoaded)
      return;

    if ((bool)args.NewValue)
    {
      if (RestoreDockedProtocolLayoutIfNeeded())
        UpdateDockedInspectionProtocol(_inspectionProtocolVisible);

      _dockedProtocolSuspended = false;
      _dockedProtocolWorkspace.SetFloatingWindowsVisible(true);
    }
    else
    {
      SuspendDockedProtocolWorkspace();
    }
  }

  private void SaveDockedProtocolLayout()
  {
    if (!_dockedProtocolLayoutReady || _dockedProtocolWorkspace == null ||
        _dockedProtocolLayoutRole is not { } role || string.IsNullOrWhiteSpace(DockedProtocolWorkspaceKey))
      return;

    try
    {
      new SelfControlProtocolLayoutPersistence(new UiLayoutStorage()).Save(
        DockedProtocolWorkspaceKey, role, _dockedProtocolWorkspace);
    }
    catch (Exception exception)
    {
      Ask.LogLib.LoggerUtility.LogException("Не удалось сохранить раскладку протоколов самоконтроля.", exception);
    }
  }

  private void DockedProtocolHost_Closing(object? sender, CancelEventArgs args)
  {
    if (!_dockedProtocolSuspended)
      SaveDockedProtocolLayout();
  }

  /// <summary>
  /// Saves while floating windows are still available, avoiding a later redundant save on unload.
  /// </summary>
  private void SuspendDockedProtocolWorkspace()
  {
    if (_dockedProtocolWorkspace == null || _dockedProtocolSuspended)
      return;

    SaveDockedProtocolLayout();
    _dockedProtocolSuspended = true;
    _dockedProtocolWorkspace.SetFloatingWindowsVisible(false);
  }

  private void DetachDockedProtocolLayoutHost()
  {
    if (_dockedProtocolLayoutHost != null)
      _dockedProtocolLayoutHost.Closing -= DockedProtocolHost_Closing;

    _dockedProtocolLayoutHost = null;
  }

  /// <summary>
  /// Permanently releases the docking layout when its outer tab is closed, not just switched away.
  /// Late results must not recreate any floating window for the closed view.
  /// </summary>
  internal void CloseDockedProtocolWorkspace()
  {
    if (_dockedProtocolClosed)
      return;

    if (!_dockedProtocolSuspended)
      SaveDockedProtocolLayout();

    _dockedProtocolClosed = true;
    _dockedProtocolSuspended = true;
    IsVisibleChanged -= DockedProtocol_VisibilityChanged;
    DetachDockedProtocolLayoutHost();

    if (_dockedProtocolWorkspace == null)
      return;

    // Replacing the AvalonDock layout releases both live and hidden floating window controls.
    _dockedProtocolWorkspace.SetContent(ExecutionWorkspacePane.Protocol, null);
    _dockedProtocolWorkspace.SetContent(ExecutionWorkspacePane.Result, null);
    _dockedProtocolWorkspace.ResetLayout();
  }

  private void UnloadDockedProtocolWorkspace()
  {
    if (_dockedProtocolWorkspace == null)
      return;

    SuspendDockedProtocolWorkspace();
    DetachDockedProtocolLayoutHost();
  }
}
