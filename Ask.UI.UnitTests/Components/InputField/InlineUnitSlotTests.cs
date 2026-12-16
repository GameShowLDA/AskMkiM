using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Controls;
using Ask.UI.Components.TextBoxPlaceholder;

namespace Ask.UI.UnitTests.Components.InputField;

public sealed class InlineUnitSlotTests
{
  [Theory]
  [InlineData("", false)]
  [InlineData("   ", false)]
  [InlineData(", ", false)]
  [InlineData(", V", true)]
  [InlineData("s", true)]
  public void ParameterFrameOnlyReservesSpaceForANonemptyUnit(string unit, bool hasUnit)
  {
    ExceptionDispatchInfo? failure = null;
    var thread = new Thread(() =>
    {
      try
      {
        var input = new TextBoxPlaceholder { UseParameterFrame = true, Unit = unit };
        input.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        input.Measure(new Size(214, 44));
        var slot = Assert.IsType<Border>(input.FindName("InlineUnitSlot"));
        Assert.Equal(hasUnit ? Visibility.Visible : Visibility.Collapsed, slot.Visibility);
        Assert.Equal(hasUnit, slot.DesiredSize.Width > 0);
      }
      catch (Exception ex)
      {
        failure = ExceptionDispatchInfo.Capture(ex);
      }
    });
    thread.SetApartmentState(ApartmentState.STA);
    thread.Start();
    thread.Join();
    failure?.Throw();
  }
}
