using Ask.Core.Services.Config.AppSettings;
using Ask.Core.Shared.DTO.Protocol;
using Ask.Core.Shared.Metadata.Enums.UiEnums;
using System.Windows;
using static Ask.LogLib.LoggerUtility;

namespace UI.Theme
{
  public static class ThemeManager
  {
    private static ResourceDictionary? _currentThemeDict;

    public static void ApplyThemeAsync(ThemeMode theme)
    {
      LogInformation($"[ThemeManager] Вызван ApplyThemeAsync. Тема = {theme}");

      var uri = GetThemeUri(theme);

      var newThemeDict = (ResourceDictionary)Application.LoadComponent(uri);
      LogInformation($"[ThemeManager] Словарь успешно загружен: {uri}");

      var dictionaries = Application.Current.Resources.MergedDictionaries;
      int currentIndex = _currentThemeDict == null ? -1 : dictionaries.IndexOf(_currentThemeDict);
      if (currentIndex >= 0)
        dictionaries[currentIndex] = newThemeDict;
      else
        dictionaries.Add(newThemeDict);

      _currentThemeDict = newThemeDict;
      ShowMessageModel.RefreshThemePalette();
    }

    private static Uri GetThemeUri(ThemeMode theme) =>
      theme == ThemeMode.Light
        ? new Uri("/UI;component/Resources/Theme/light.custom.xaml", UriKind.Relative)
        : new Uri("/UI;component/Resources/Theme/dark.custom.xaml", UriKind.Relative);

    private static bool _initialized;

    public static void Initialize()
    {
      if (_initialized) return;
      _initialized = true;
      ThemeSettings.ThemeChanged += ApplyThemeAsync;
    }
  }
}
