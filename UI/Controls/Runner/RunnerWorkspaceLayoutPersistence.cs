using System.IO;
using Ask.Core.Shared.Metadata.Enums.RoleEnums;
using Ask.DataBase.Provider.Services;
using Ask.UI.ThirdParty.Docking.Integration.ExecutionWorkspace;

namespace UI.Controls.Runner;

internal sealed class RunnerWorkspaceLayoutPersistence(UiLayoutStorage storage, string legacyDirectory)
{
  private const string Workspace = "runner";

  internal RunnerWorkspaceLayoutPersistence() : this(new UiLayoutStorage(), Path.Combine(
    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AskMkiM", "runner-layout"))
  {
  }

  internal void Restore(RoleType role, ExecutionWorkspaceControl workspace)
  {
    var saved = storage.Read(Workspace, role);
    if (saved != null)
    {
      Apply(workspace, saved);
      return;
    }

    var path = Path.Combine(legacyDirectory, $"{role}.avalondock.json");
    var json = ReadIfPresent(path);
    if (json == null)
      return;

    var display = ReadIfPresent(FloatingWindowPlacementStore.GetCompanionPath(path));
    if (!workspace.TryRestoreLayoutData(json, display))
      return;

    // Do not overwrite a newer save or explicit reset made while reading the old files.
    if (!storage.TryImport(Workspace, role, new UiLayoutData(json, display)))
      Apply(workspace, storage.Read(Workspace, role));
  }

  internal void Save(RoleType role, ExecutionWorkspaceControl workspace)
  {
    var (layoutJson, displayXml) = workspace.CaptureLayoutData();
    storage.Save(Workspace, role, new UiLayoutData(layoutJson, displayXml));
  }

  internal void Reset(RoleType role) => storage.Reset(Workspace, role);

  private static void Apply(ExecutionWorkspaceControl workspace, UiLayoutData? data)
  {
    if (data?.LayoutJson is { } json)
      workspace.TryRestoreLayoutData(json, data.DisplayXml);
    else
      workspace.ResetLayout();
  }

  private static byte[]? ReadIfPresent(string path)
  {
    try
    {
      return File.ReadAllBytes(path);
    }
    catch (FileNotFoundException)
    {
      return null;
    }
    catch (DirectoryNotFoundException)
    {
      return null;
    }
  }
}
