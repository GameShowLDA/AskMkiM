using Ask.Core.Services.Errors.Models;
using Ask.Core.Shared.Metadata.Enums.TranslationEnums.Commands;
using Ask.UI.Components.InputField;
using Ask.UI.Components.InputField.Controls;
using System.Globalization;

namespace Ask.UI.UnitTests.Components.InputField
{
  public sealed class ElectricalInputValidationTests
  {
    [Fact]
    public void Validate_ReturnsParameterErrorForInvalidValue()
    {
      RunInSta(() =>
      {
        var control = new ElectricalInput
        {
          Role = ElectricalInputRole.Parameter,
          Text = "invalid"
        };

        var error = control.Validate();

        Assert.NotNull(error);
        Assert.Equal(ErrorCode.Metrology_Validation_InvalidParameter, error.Code);
      });
    }

    [Fact]
    public void Validate_ReturnsVoltageErrorForInvalidValue()
    {
      RunInSta(() =>
      {
        var control = new ElectricalInput
        {
          Role = ElectricalInputRole.Voltage,
          Text = "invalid"
        };

        var error = control.Validate();

        Assert.NotNull(error);
        Assert.Equal(ErrorCode.Metrology_Validation_InvalidVoltage, error.Code);
      });
    }

    [Fact]
    public void Validate_ReturnsVoltageErrorForFractionalValue()
    {
      RunInSta(() =>
      {
        var control = new ElectricalInput
        {
          Role = ElectricalInputRole.Voltage,
          Text = "10.5"
        };

        var error = control.Validate();

        Assert.NotNull(error);
        Assert.Equal(ErrorCode.Metrology_Validation_InvalidVoltage, error.Code);
      });
    }

    [Fact]
    public void Validate_ReturnsNullForIntegerVoltage()
    {
      RunInSta(() =>
      {
        var control = new ElectricalInput
        {
          Role = ElectricalInputRole.Voltage,
          Text = "10"
        };

        var error = control.Validate();

        Assert.Null(error);
      });
    }

    [Fact]
    public void Validate_ReturnsNullForValidParameter()
    {
      RunInSta(() =>
      {
        var control = new ElectricalInput
        {
          Role = ElectricalInputRole.Parameter,
          Text = "10.5"
        };

        var error = control.Validate();

        Assert.Null(error);
      });
    }

    [Theory]
    [InlineData(false, "", false)]
    [InlineData(false, "1001", false)]
    [InlineData(true, "1001", true)]
    [InlineData(true, "0", true)]
    [InlineData(true, "", true)]
    [InlineData(true, "1", false)]
    [InlineData(true, "1000", false)]
    public void RangeWarning_OnlyShowsInvalidValueAfterLeavingEditor(bool hasLeftEditor, string value, bool showWarning)
    {
      var warning = new ElectricalRangeHintConverter().Convert(
        new object[] { MeasurementTypeCommand.SI, "Allowed range: {0} {1}", ", MOhm", hasLeftEditor, value },
        typeof(string), null!, CultureInfo.InvariantCulture);

      Assert.Equal(showWarning ? "Allowed range: 1–1000 MOhm" : string.Empty, warning);
    }

    private static void RunInSta(Action action)
    {
      Exception? exception = null;
      var thread = new Thread(() =>
      {
        try
        {
          action();
        }
        catch (Exception ex)
        {
          exception = ex;
        }
      });

      thread.SetApartmentState(ApartmentState.STA);
      thread.Start();
      thread.Join();

      if (exception != null)
        throw new InvalidOperationException(exception.ToString(), exception);
    }
  }
}
