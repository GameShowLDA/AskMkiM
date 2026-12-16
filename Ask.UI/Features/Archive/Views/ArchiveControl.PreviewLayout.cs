using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Ask.Core.Services.Config.AppSettings;
using Ask.Core.Shared.Metadata.Enums.RoleEnums;
using Ask.DataBase.Provider.Services;
using Ask.UI.Features.Archive.Services;
using static Ask.LogLib.LoggerUtility;

namespace Ask.UI.Features.Archive.Views;

public partial class ArchiveControl
{
  private ArchivePreviewLayout? _previewLayout;
  private RoleType? _previewLayoutRole;
  private double _previewFilesShare = ArchivePreviewLayout.DefaultFilesShare;

  private ArchivePreviewLayout PreviewLayout => _previewLayout ??= new ArchivePreviewLayout(new UiLayoutStorage());

  private void ApplyPreviewLayout()
  {
    var role = RoleAuthorizationConfig.CurrentRole;
    if (_previewLayoutRole != role)
    {
      _previewLayoutRole = role;
      _previewFilesShare = ArchivePreviewLayout.DefaultFilesShare;
      if (role is { } activeRole)
      {
        try { _previewFilesShare = PreviewLayout.Read(activeRole); }
        catch (Exception ex) { LogException("Не удалось загрузить пропорции панелей архива.", ex); }
      }
    }

    ArchivePreviewLayout.Apply(FilesRowDefinition, EditorRowDefinition, _previewFilesShare);
  }

  private void RightSplitter_DragCompleted(object sender, DragCompletedEventArgs e)
  {
    if (!e.Canceled)
      SavePreviewLayout();
  }

  private void RightSplitter_KeyUp(object sender, System.Windows.Input.KeyEventArgs e)
  {
    if (e.Key is Key.Up or Key.Down)
      SavePreviewLayout();
  }

  private void SavePreviewLayout()
  {
    if (!RightSplitter.IsVisible)
      return;

    if (_previewLayoutRole != RoleAuthorizationConfig.CurrentRole)
    {
      ApplyPreviewLayout();
      return;
    }

    if (_previewLayoutRole is not { } role ||
        ArchivePreviewLayout.GetFilesShare(FilesRowDefinition, EditorRowDefinition) is not { } share ||
        Math.Abs(share - _previewFilesShare) < 0.0001)
      return;

    _previewFilesShare = share;
    try { PreviewLayout.Save(role, share); }
    catch (Exception ex) { LogException("Не удалось сохранить пропорции панелей архива.", ex); }
  }
}