using Ask.Engine.ControlCommandAnalyser.Model;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Ask.UI.Windows;

/// <summary>
/// Выбор одного из напряжений, заданных в команде ПИ.
/// </summary>
public partial class PiVoltageSelectionWindow : Window
{
  public PiVoltageSelectionWindow(PiVoltageOptions options)
  {
    ArgumentNullException.ThrowIfNull(options);
    InitializeComponent();

    VoltageList.ItemsSource = options.Alternatives
      .Select(voltage => new VoltageChoice(voltage, "Альтернативное"))
      .Prepend(new VoltageChoice(options.Primary, "Основное"))
      .ToArray();
  }

  /// <summary>Напряжение в вольтах; null, если окно закрыли без подтверждения.</summary>
  public double? SelectedVoltage { get; private set; }

  private void Window_Loaded(object sender, RoutedEventArgs e) => VoltageList.Focus();

  private void VoltageList_SelectionChanged(object sender, SelectionChangedEventArgs e) =>
    ConfirmButton.IsEnabled = VoltageList.SelectedItem is VoltageChoice;

  private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
  {
    if (Keyboard.Modifiers != ModifierKeys.None)
      return;

    switch (e.Key)
    {
      case Key.Up:
      case Key.Down:
        int current = VoltageList.SelectedIndex;
        int next = current < 0 ? 0 : Math.Clamp(current + (e.Key == Key.Up ? -1 : 1), 0, VoltageList.Items.Count - 1);
        VoltageList.SelectedIndex = next;
        VoltageList.ScrollIntoView(VoltageList.SelectedItem);
        VoltageList.Focus();
        break;
      case Key.Enter:
        if (!e.IsRepeat)
        {
          if (CloseButton.IsKeyboardFocusWithin)
            DialogResult = false;
          else
            ConfirmSelection();
        }
        break;
      case Key.Escape:
        DialogResult = false;
        break;
      default:
        return;
    }

    e.Handled = true;
  }

  private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
  {
    if (e.ButtonState == MouseButtonState.Pressed)
      DragMove();
  }

  private void CloseButton_Click(object sender, RoutedEventArgs e) => DialogResult = false;

  private void ConfirmButton_Click(object sender, RoutedEventArgs e) => ConfirmSelection();

  private void ConfirmSelection()
  {
    if (VoltageList.SelectedItem is not VoltageChoice choice)
      return;

    SelectedVoltage = choice.Voltage;
    DialogResult = true;
  }

  private sealed record VoltageChoice(double Voltage, string Kind)
  {
    public string VoltageLabel => $"{Voltage} В";
    public string Label => $"{VoltageLabel}, {Kind}";
  }
}
