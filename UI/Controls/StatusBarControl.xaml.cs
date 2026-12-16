using System.Windows.Controls;
using System.Windows.Input;

namespace UI.Controls
{
  /// <summary>
  /// Логика взаимодействия для StatusBarControl.xaml
  /// </summary>
  public partial class StatusBarControl : UserControl
  {
    public StatusBarControl()
    {
      InitializeComponent();
    }

    public interface IZoomInput
    {
      void ApplyZoom(string text);
      void FocusZoomEditor();
    }

    private void ZoomInput_GotKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e) =>
      ZoomInput.SelectAll();

    private void ZoomInput_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e) =>
      CommitZoomInput();

    internal bool HandlesZoomKey(Key key) => ZoomInput.IsKeyboardFocused &&
      Keyboard.Modifiers == ModifierKeys.None && key is Key.Enter or Key.Escape;

    private void ZoomInput_PreviewKeyDown(object sender, KeyEventArgs e)
    {
      if (!HandlesZoomKey(e.Key))
        return;

      e.Handled = true;
      if (e.Key == Key.Enter)
        CommitZoomInput();
      else
        ZoomInput.GetBindingExpression(TextBox.TextProperty)?.UpdateTarget();

      (DataContext as IZoomInput)?.FocusZoomEditor();
    }

    private void CommitZoomInput()
    {
      (DataContext as IZoomInput)?.ApplyZoom(ZoomInput.Text);
      ZoomInput.GetBindingExpression(TextBox.TextProperty)?.UpdateTarget();
    }

    public interface ICommandProvider
    {
      ICommand ChangeEncodingCommand { get; }
      ICommand ToggleEncodingCommand { get; }
    }

    /// <summary>
    /// Обработчик нажатия правой кнопкой мыши по полю с кодировкой. При нажатии открывает весь список кодировок для выбора.
    /// </summary>
    /// <param name="sender"></param>
    /// <param name="e"></param>
    private void EncodingButton_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
      if (DataContext is ICommandProvider provider && provider.ChangeEncodingCommand.CanExecute(e))
      {
        provider.ChangeEncodingCommand.Execute(e);
      }
    }

  }
}
