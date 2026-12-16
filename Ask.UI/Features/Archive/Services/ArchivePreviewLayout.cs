using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using Ask.Core.Shared.Metadata.Enums.RoleEnums;
using Ask.DataBase.Provider.Services;

namespace Ask.UI.Features.Archive.Services;

internal sealed class ArchivePreviewLayout(UiLayoutStorage storage)
{
  internal const string Workspace = "archive-preview";
  internal const double DefaultFilesShare = 0.5;

  internal double Read(RoleType role)
  {
    if (storage.Read(Workspace, role)?.LayoutJson is not { Length: > 0 } bytes)
      return DefaultFilesShare;

    try
    {
      var layout = JsonSerializer.Deserialize<Layout>(bytes);
      return layout is { FilesShare: > 0 and < 1 } ? layout.FilesShare : DefaultFilesShare;
    }
    catch (JsonException)
    {
      return DefaultFilesShare;
    }
  }

  internal void Save(RoleType role, double filesShare)
  {
    if (filesShare is > 0 and < 1)
      storage.Save(Workspace, role, new UiLayoutData(
        JsonSerializer.SerializeToUtf8Bytes(new Layout(filesShare)), null));
  }

  internal static void Apply(RowDefinition files, RowDefinition editor, double filesShare)
  {
    files.Height = new GridLength(filesShare, GridUnitType.Star);
    editor.Height = new GridLength(1 - filesShare, GridUnitType.Star);
  }

  internal static double? GetFilesShare(RowDefinition files, RowDefinition editor)
  {
    if (!files.Height.IsStar || !editor.Height.IsStar)
      return null;
    var share = files.Height.Value / (files.Height.Value + editor.Height.Value);
    return share is > 0 and < 1 ? share : null;
  }

  private sealed record Layout(double FilesShare);
}