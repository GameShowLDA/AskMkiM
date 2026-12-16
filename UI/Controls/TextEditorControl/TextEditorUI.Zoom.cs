using System.Globalization;
using Ask.Core.Services.Config.AppSettings;
using Ask.Core.Shared.Metadata.Enums.FileEnums;
using Ask.Core.Shared.Metadata.Enums.RoleEnums;
using Ask.DataBase.Provider.Services;
using static Ask.LogLib.LoggerUtility;

namespace UI.Controls.TextEditorControl;

public partial class TextEditorUI
{
  private const double MinWheelFontSize = 12;
  private const double MaxWheelFontSize = 48;
  private const double WheelStep = 1;

  private static EditorZoomSettings? _zoomSettings;
  private static RoleType? _zoomRole;
  private static double _sharedZoom = EditorZoomSettings.DefaultPercent;
  private static event Action? SharedZoomChanged;

  private double _defaultFontSize;
  private double _displayedZoom = EditorZoomSettings.DefaultPercent;

  internal bool HasPersistentZoom { get; private set; }
  internal string ZoomPercentText => _displayedZoom.ToString("0.##", CultureInfo.CurrentCulture);
  internal event EventHandler? ZoomPercentChanged;

  public static TextEditorUI CreateReadOnlyProgramPreview()
  {
    var preview = new TextEditorUI(FileType.PK) { IsReadOnly = true };
    preview.SetLiveDiagnosticsEnabled(false);
    preview.TextEditor.AllowDrop = false;
    preview.TextEditor.Tag = null;
    preview.TextEditor.WordWrap = false;
    preview.EnablePersistentZoom();
    return preview;
  }

  internal void EnablePersistentZoom()
  {
    if (HasPersistentZoom || FileType is not (FileType.None or FileType.PK or FileType.PKW))
      return;

    HasPersistentZoom = true;
    Loaded += (_, _) =>
    {
      SharedZoomChanged += ApplySharedZoom;
      RoleAuthorizationConfig.CurrentRoleChanged += OnZoomRoleChanged;
      ApplySharedZoom();
    };
    Unloaded += (_, _) =>
    {
      SharedZoomChanged -= ApplySharedZoom;
      RoleAuthorizationConfig.CurrentRoleChanged -= OnZoomRoleChanged;
    };
    if (IsLoaded)
    {
      SharedZoomChanged += ApplySharedZoom;
      RoleAuthorizationConfig.CurrentRoleChanged += OnZoomRoleChanged;
    }
    ApplySharedZoom();
  }

  private static EditorZoomSettings ZoomSettings => _zoomSettings ??= new(new UiLayoutStorage());

  private static void LoadCurrentRoleZoom()
  {
    var role = RoleAuthorizationConfig.CurrentRole;
    if (_zoomRole == role)
      return;

    _zoomRole = role;
    _sharedZoom = EditorZoomSettings.DefaultPercent;
    if (role is { } activeRole)
    {
      try { _sharedZoom = ZoomSettings.Read(activeRole); }
      catch (Exception ex) { LogException("Не удалось загрузить масштаб редактора.", ex); }
    }
  }

  private void OnZoomRoleChanged()
  {
    if (Dispatcher.CheckAccess())
      ApplySharedZoom();
    else
      Dispatcher.InvokeAsync(() => { if (IsLoaded) ApplySharedZoom(); });
  }

  private void ApplySharedZoom()
  {
    LoadCurrentRoleZoom();
    textEditor.FontSize = _defaultFontSize * (_sharedZoom / 100);
    if (Math.Abs(_displayedZoom - _sharedZoom) < 0.000001)
      return;
    _displayedZoom = _sharedZoom;
    ZoomPercentChanged?.Invoke(this, EventArgs.Empty);
  }

  internal void ApplyZoomText(string text)
  {
    if (HasPersistentZoom && text != ZoomPercentText && EditorZoomSettings.TryParse(text, out var percent))
      SetZoomPercent(percent);
  }

  private void SetZoomPercent(double percent)
  {
    LoadCurrentRoleZoom();
    if (Math.Abs(percent - _sharedZoom) < 0.000001)
      return;

    _sharedZoom = percent;
    ApplySharedZoom();
    SharedZoomChanged?.Invoke();
    if (_zoomRole is { } role)
    {
      try { ZoomSettings.Save(role, percent); }
      catch (Exception ex) { LogException("Не удалось сохранить масштаб редактора.", ex); }
    }
  }

  internal static double StepFontSize(double currentSize, bool increase)
  {
    // Outside the old wheel limits, return gradually from a manually entered zoom.
    return increase
      ? (currentSize >= MaxWheelFontSize ? currentSize : Math.Min(currentSize + WheelStep, MaxWheelFontSize))
      : (currentSize <= MinWheelFontSize ? currentSize : Math.Max(currentSize - WheelStep, MinWheelFontSize));
  }

  private void Zoom(bool increase)
  {
    var size = StepFontSize(textEditor.FontSize, increase);
    if (HasPersistentZoom)
      SetZoomPercent(Math.Clamp(size / _defaultFontSize * 100, EditorZoomSettings.MinPercent, EditorZoomSettings.MaxPercent));
    else
      textEditor.FontSize = size;
  }

  private void ResetZoom()
  {
    if (HasPersistentZoom)
      SetZoomPercent(EditorZoomSettings.DefaultPercent);
    else
      textEditor.FontSize = _defaultFontSize;
  }
}
