using CommunityToolkit.Mvvm.Input;
using MainWindowProgram.Services;

namespace MainWindowProgram.ViewModels
{
  /// <summary>
  /// ViewModel для административного раздела интерфейса.
  /// Предоставляет команды для взаимодействия с административными функциями:
  /// работа с ППУ, логами, USB и отправкой команд.
  /// </summary>
  public partial class AdminViewModel
  {
    private readonly AdminServices _service;

    /// <summary>
    /// Инициализирует новый экземпляр класса <see cref="AdminViewModel"/>.
    /// </summary>
    public AdminViewModel(AdminServices service)
    {
      _service = service;
    }

    /// <summary>Команда открытия интерфейса управления ППУ.</summary>
    [RelayCommand]
    private void Gpt() => _service.OpenGptServiceAsync();

    /// <summary>
    /// Открывает вкладку сервисных утилит.
    /// </summary>
    [RelayCommand]
    private void ServiceUtilities() => _service.OpenServiceUtilities();

    /// <summary>
    /// Открывает вкладку базы данных.
    /// </summary>
    [RelayCommand]
    private void Database() => _service.OpenDatabase();

    [RelayCommand]
    private void AutoTests() => _service.OpenAutoTests();

    /// <summary>Сбрасывает просмотр текущего выпуска для роли root.</summary>
    [RelayCommand]
    private async Task ResetReleaseNotesView() => await _service.ResetReleaseNotesViewAsync();

    [RelayCommand]
    private void Protocol() => _service.ProtocolTest();

    [RelayCommand]
    private void ProtocolBase() => _service.ProtocolBaseTest();

    [RelayCommand]
    private async Task Console() => await _service.StartConsoleTest();
  }
}
