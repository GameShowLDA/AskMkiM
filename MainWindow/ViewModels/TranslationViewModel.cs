using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MainWindowProgram.Services;

namespace MainWindowProgram.ViewModels
{
  /// <summary>
  /// ViewModel для работы с переводом (сборкой и запуском программ контроля).
  /// </summary>
  public partial class TranslationViewModel : ObservableObject
  {
    private readonly TranslationServices _service;

    /// <summary>
    /// Создаёт новый экземпляр <see cref="TranslationViewModel"/>.
    /// </summary>
    public TranslationViewModel(TranslationServices service)
    {
      _service = service;
      CommandManager.RequerySuggested += RefreshCommandAvailability;
    }

    /// <summary>
    /// Команда запуска сборки программы контроля.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanBuild))]
    private async Task BuildAsync() => await _service.BuildAsync();

    /// <summary>
    /// Команда запуска исполнителя программы контроля.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanRun))]
    private async Task RunAsync()
    {
      await _service.RunAsync();
    }

    /// <summary>
    /// Запускает программу контроля пошагово с выполнением поверх блоков.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanRun))]
    private async Task RunStepByStepModeAsync() =>
      await _service.RunAsync(startStepByStep: true, isStepInto: false);

    /// <summary>
    /// Запускает программу контроля пошагово с заходом внутрь блоков.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanRun))]
    private async Task RunStepIntoModeAsync() =>
      await _service.RunAsync(startStepByStep: true, isStepInto: true);

    private bool CanBuild() => _service.CanBuild();
    private bool CanRun() => _service.CanRun();

    private void RefreshCommandAvailability(object? sender, EventArgs e)
    {
      BuildCommand.NotifyCanExecuteChanged();
      RunCommand.NotifyCanExecuteChanged();
      RunStepByStepModeCommand.NotifyCanExecuteChanged();
      RunStepIntoModeCommand.NotifyCanExecuteChanged();
    }
  }
}
