using Ask.Core.Shared.Metadata.Enums.RoleEnums;
using Ask.DataBase.Provider.Services;
using Ask.UI.ThirdParty.Docking.Integration.ExecutionWorkspace;

namespace Ask.UI.Controls.ProtocolNew;

/// <summary>
/// Persists the current two-pane layout with the same role-scoped SQLite storage as the executor.
/// </summary>
internal sealed class SelfControlProtocolLayoutPersistence(UiLayoutStorage storage)
{
  internal void Restore(string workspaceKey, RoleType role, ExecutionWorkspaceControl workspace)
  {
    var data = storage.Read(workspaceKey, role);
    if (data?.LayoutJson is { Length: > 0 } json)
      workspace.TryRestoreLayoutData(json, data.DisplayXml);
    else
      workspace.ResetLayout();
  }

  internal void Save(string workspaceKey, RoleType role, ExecutionWorkspaceControl workspace)
  {
    var (json, display) = workspace.CaptureLayoutData();
    storage.Save(workspaceKey, role, new UiLayoutData(json, display));
  }
}
