using System.Globalization;
using System.Windows;
using System.Windows.Controls;

namespace UI.Controls.Calendar;

public partial class CalendarDateField : UserControl
{
  private static readonly CultureInfo DateCulture = CultureInfo.GetCultureInfo("ru-RU");

  public CalendarDateField() => InitializeComponent();

  public bool TryGetDate(out DateTime? date)
  {
    date = null;
    string text = DateText.Text.Trim();
    if (text.Length == 0)
      return true;

    if (!DateTime.TryParseExact(text, "dd.MM.yyyy", DateCulture, DateTimeStyles.None, out DateTime parsed))
      return false;

    date = parsed.Date;
    return true;
  }

  public void Clear()
  {
    CalendarPopup.IsOpen = false;
    DateText.Clear();
  }

  private void CalendarButton_Click(object sender, RoutedEventArgs e)
  {
    if (CalendarPopup.IsOpen)
    {
      CalendarPopup.IsOpen = false;
      return;
    }

    DateCalendar.ShowDate(TryGetDate(out var date) ? date ?? DateTime.Today : DateTime.Today);
    CalendarPopup.IsOpen = true;
    DateCalendar.Focus();
  }

  private void Calendar_SelectedDateChanged(object? sender, EventArgs e)
  {
    DateText.Text = DateCalendar.SelectedDate.ToString("dd.MM.yyyy", DateCulture);
    Calendar_CloseRequested(sender, e);
  }

  private void Calendar_CloseRequested(object? sender, EventArgs e)
  {
    CalendarPopup.IsOpen = false;
    CalendarButton.Focus();
  }
}
