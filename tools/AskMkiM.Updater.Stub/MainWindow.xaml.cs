using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using AskMkiM.Updater.Core;
using AskMkiM.Updater.Core.Models;
using Microsoft.Win32;

namespace AskMkiM.Updater.Stub;

/// <summary>
/// Предоставляет интерфейс установки автономного обновления.
/// </summary>
public partial class MainWindow : Window
{
  private readonly UpdateInstallationService _installer = new();
  private bool _installing;
  private OpenedUpdatePackage? _package;
  private InstallationTarget? _target;

  /// <summary>Создаёт окно установки обновления.</summary>
  public MainWindow() => InitializeComponent();

  private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
  {
    if (e.ClickCount == 2)
    {
      ToggleWindowState();
      return;
    }

    if (e.LeftButton == MouseButtonState.Pressed)
    {
      DragMove();
    }
  }

  private void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

  private void Maximize_Click(object sender, RoutedEventArgs e) => ToggleWindowState();

  private void Close_Click(object sender, RoutedEventArgs e) => Close();

  private void Window_StateChanged(object? sender, EventArgs e)
  {
    OuterBorder.CornerRadius = WindowState == WindowState.Maximized
      ? new CornerRadius(0)
      : new CornerRadius(18);
  }

  private void ToggleWindowState()
  {
    WindowState = WindowState == WindowState.Maximized
      ? WindowState.Normal
      : WindowState.Maximized;
  }

  private async void Window_Loaded(object sender, RoutedEventArgs e)
  {
    SetBusy(true);
    try
    {
      string executablePath = Environment.ProcessPath
        ?? throw new InvalidOperationException("Не удалось определить путь к файлу обновления.");
      _package = await Task.Run(() => UpdatePackageReader.OpenAsync(executablePath));
      NewVersionTextBlock.Text = _package.Manifest.Version;
      PackageVersionTextBlock.Text = $"Пакет версии {_package.Manifest.Version}";
      TargetPathTextBox.Text = InstallationPathStore.FindExistingInstallation() ?? @"C:\";
      RefreshTargetVersion();
    }
    catch (Exception ex)
    {
      StatusTextBlock.Text = ex.Message;
      MessageBox.Show(this, ex.Message, "Повреждённое обновление", MessageBoxButton.OK, MessageBoxImage.Error);
    }
    finally
    {
      SetBusy(false);
      UpdateButtonState();
    }
  }

  protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
  {
    if (_installing) e.Cancel = true;
    base.OnClosing(e);
  }

  protected override void OnClosed(EventArgs e)
  {
    _package?.Dispose();
    base.OnClosed(e);
  }

  private void BrowseTarget_Click(object sender, RoutedEventArgs e)
  {
    if (_installing) return;
    var dialog = new OpenFolderDialog { Title = "Выберите папку установки AskMkiM" };
    string? initial = _target?.DirectoryPath;
    while (!string.IsNullOrEmpty(initial) && !Directory.Exists(initial))
      initial = Path.GetDirectoryName(initial);
    if (!string.IsNullOrEmpty(initial)) dialog.InitialDirectory = initial;
    if (dialog.ShowDialog(this) == true) TargetPathTextBox.Text = dialog.FolderName;
  }

  private async void Update_Click(object sender, RoutedEventArgs e)
  {
    if (_installing || _package is null || _target is null) return;
    InstallationTarget target = _target;
    if (target.Mode == InstallationMode.Update && UpdateInstallationService.IsApplicationRunning(target.ExecutablePath))
    {
      MessageBox.Show(
        this,
        "Закройте AskMkiM и повторите установку.",
        "Приложение запущено",
        MessageBoxButton.OK,
        MessageBoxImage.Warning);
      return;
    }

    OpenedUpdatePackage package = _package;
    string targetExecutable = target.ExecutablePath;
    bool freshInstall = target.Mode == InstallationMode.FreshInstall;
    _installing = true;
    SetBusy(true);
    StatusTextBlock.Text = string.Empty;
    try
    {
      var progress = new Progress<string>(AppendStatus);
      UpdateInstallationResult result = await Task.Run(() => _installer.InstallAsync(package, targetExecutable,
        progress, expectedMode: target.Mode));
      try { InstallationPathStore.Save(targetExecutable); }
      catch (Exception ex) { AppendStatus($"Не удалось запомнить путь: {ex.Message}"); }

      string success = result.Mode == InstallationMode.FreshInstall
        ? $"AskMkiM версии {result.InstalledManifest.Version} установлен."
        : $"AskMkiM обновлён с версии {result.PreviousVersion!.Version} до {result.InstalledManifest.Version}.";
      MessageBoxResult start = MessageBox.Show(
        this,
        $"{success}\n\nЗапустить приложение?",
        result.Mode == InstallationMode.FreshInstall ? "Установка завершена" : "Обновление установлено",
        MessageBoxButton.YesNo,
        MessageBoxImage.Information);
      if (start == MessageBoxResult.Yes)
      {
        try
        {
          Process.Start(new ProcessStartInfo(targetExecutable)
          {
            UseShellExecute = true,
            WorkingDirectory = target.DirectoryPath,
          });
        }
        catch (Exception ex)
        {
          MessageBox.Show(this, $"Программа установлена, но не удалось её запустить.\n\n{ex.Message}",
            "Ошибка запуска", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
      }

      _installing = false;
      Close();
    }
    catch (Exception ex)
    {
      _installing = false;
      AppendStatus($"Ошибка: {ex.Message}");
      MessageBox.Show(
        this,
        freshInstall ? $"Программа не установлена.\n\n{ex.Message}" : $"Обновление не установлено.\n\n{ex.Message}",
        freshInstall ? "Ошибка установки" : "Ошибка обновления",
        MessageBoxButton.OK,
        MessageBoxImage.Error);
    }
    finally
    {
      SetBusy(false);
      UpdateButtonState();
    }
  }

  private void TargetPath_Changed(object sender, TextChangedEventArgs e)
  {
    if (!IsLoaded) return;
    RefreshTargetVersion();
  }

  private void RefreshTargetVersion()
  {
    try
    {
      _target = InstallationTarget.ResolveSelection(TargetPathTextBox.Text);
      bool fresh = _target.Mode == InstallationMode.FreshInstall;
      CurrentVersionTextBlock.Text = _target.CurrentVersion?.Version ?? "Не установлена";
      ActionTextBlock.Text = fresh ? "Установить" : "Обновить";
      ModeTitleTextBlock.Text = fresh ? "Установка AskMkiM" : "Обновление AskMkiM";
      ModeInfoTextBlock.Text = fresh
        ? "Чистая установка: в выбранной папке будет создан каталог AskMkiM\\Bin. База данных и настройки создадутся при первом запуске."
        : "Перед заменой файлов будет создана резервная копия программы, базы данных и настроек. Архивы, история и пользовательские данные не изменяются.";
      string blockingReason = _package is null
        ? "Пакет ещё не загружен."
        : _target.CurrentVersion is null ? string.Empty
          : ApplicationVersionComparer.GetBlockingReason(_target.CurrentVersion, _package.Manifest);
      StatusTextBlock.Text = string.IsNullOrEmpty(blockingReason)
        ? fresh ? $"Можно установить новую копию AskMkiM в:\n{_target.DirectoryPath}"
          : $"Установка найдена. Будет обновлена:\n{_target.DirectoryPath}"
        : blockingReason;
    }
    catch (Exception ex)
    {
      _target = null;
      CurrentVersionTextBlock.Text = "—";
      ActionTextBlock.Text = "Установить / обновить";
      ModeTitleTextBlock.Text = "Установка и обновление AskMkiM";
      ModeInfoTextBlock.Text = "Выберите папку для новой установки или каталог существующей системы.";
      StatusTextBlock.Text = ex.Message;
    }

    UpdateButtonState();
  }

  private void AppendStatus(string message)
  {
    StatusTextBlock.Text += $"{DateTime.Now:HH:mm:ss}  {message}{Environment.NewLine}";
  }

  private void SetBusy(bool isBusy)
  {
    ProgressBar.Visibility = isBusy ? Visibility.Visible : Visibility.Collapsed;
    TargetPathTextBox.IsEnabled = !isBusy;
    BrowseTargetButton.IsEnabled = !isBusy;
    if (isBusy) UpdateButton.IsEnabled = false;
    else UpdateButtonState();
  }

  private void UpdateButtonState()
  {
    if (!IsLoaded) return;
    UpdateButton.IsEnabled = ProgressBar.Visibility != Visibility.Visible
      && _package is not null
      && _target is not null
      && (_target.CurrentVersion is null
        || string.IsNullOrEmpty(ApplicationVersionComparer.GetBlockingReason(_target.CurrentVersion, _package.Manifest)));
  }
}
