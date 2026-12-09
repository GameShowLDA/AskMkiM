using Ask.Core.Shared.DTO.Devices.Breakdown;
using Ask.Core.Shared.Metadata.Enums.TranslationEnums.Commands;
using Ask.UI.Components.InputField;
using Ask.UI.Components.InputField.Controls;
using System.Globalization;

namespace Ask.UI.UnitTests.Components.InputField;

public sealed class ModeParameterRangeHintTests
{
  private static readonly VoltageRange IrRange = new()
  {
    MinVoltage = 50, MaxVoltage = 1000, Step = 50, Exceptions = [125],
  };

  [Theory]
  [InlineData(TimeInputRole.ExecutionTime, "0", true, "1..60")]
  [InlineData(TimeInputRole.ExecutionTime, "61", true, "1..60")]
  [InlineData(TimeInputRole.ExecutionTime, "60", true, "")]
  [InlineData(TimeInputRole.ExecutionTime, "1.5", true, "1..60")]
  [InlineData(TimeInputRole.ExecutionTime, "999", false, "")]
  [InlineData(TimeInputRole.RampTime, "0,1", true, "")]
  [InlineData(TimeInputRole.RampTime, "10", true, "")]
  [InlineData(TimeInputRole.RampTime, "10.1", true, "0.1..10")]
  public void TimeWarningChecksRangeAndFocus(TimeInputRole role, string value, bool leftField, string expected)
  {
    var actual = new ModeParameterRangeHintConverter().Convert(
      [leftField, value, "{0}..{1}", role], typeof(string), null!, CultureInfo.InvariantCulture);
    Assert.Equal(expected, actual);
  }

  [Theory]
  [InlineData("125", true, "")]
  [InlineData("126", true, "50..1000 step 50 also 125")]
  [InlineData("126", false, "")]
  [InlineData("1001", true, "50..1000 step 50 also 125")]
  [InlineData("50.5", true, "50..1000 step 50 also 125")]
  public void VoltageWarningUsesDeviceStepAndExceptions(string value, bool leftField, string expected)
  {
    var actual = new ModeParameterRangeHintConverter().Convert(
      [leftField, value, "Whole volts", IrRange, "{0}..{1} step {2}", "{0}..{1} step {2} also {3}"],
      typeof(string), null!, CultureInfo.InvariantCulture);
    Assert.Equal(expected, actual);
  }

  [Theory]
  [InlineData("60", "125", true)]
  [InlineData("61", "125", false)]
  [InlineData("60", "126", false)]
  public void StartRequiresValidTimeAndVoltage(string time, string voltage, bool canStart)
  {
    var fields = MeasurementInputRequirements.FirstPoint | MeasurementInputRequirements.LastPoint |
      MeasurementInputRequirements.Electrical | MeasurementInputRequirements.Time | MeasurementInputRequirements.Voltage;
    var actual = new RequiredMeasurementFieldsConverter().Convert(
      ["1.1.1", "1.1.2", "1", time, voltage, "", IrRange],
      typeof(bool), (fields, (MeasurementTypeCommand?)MeasurementTypeCommand.SI), CultureInfo.InvariantCulture);
    Assert.Equal(canStart, actual);
  }

  [Theory]
  [InlineData("2000", "125", true)]
  [InlineData("2000", "126", false)]
  [InlineData("invalid", "125", false)]
  public void SiTestUsesDeviceVoltageButDoesNotInheritMetrologyResistanceLimits(string resistance, string voltage, bool canStart)
  {
    var fields = MeasurementInputRequirements.FirstPoint | MeasurementInputRequirements.LastPoint |
      MeasurementInputRequirements.Electrical | MeasurementInputRequirements.Time | MeasurementInputRequirements.Voltage;
    var actual = new RequiredMeasurementFieldsConverter().Convert(
      ["1.1.1", "1.1.2", resistance, "1", voltage, "", IrRange],
      typeof(bool), (fields, (MeasurementTypeCommand?)null), CultureInfo.InvariantCulture);
    Assert.Equal(canStart, actual);
  }

  [Theory]
  [InlineData("2000", true, "")]
  [InlineData("", true, "Enter a number")]
  [InlineData("invalid", false, "")]
  public void SiTestResistanceWarningChecksFormatAfterLeavingEditor(string resistance, bool leftField, string expected)
  {
    var actual = new ElectricalRangeHintConverter().Convert(
      [null!, "Allowed: {0} {1}", "MOhm", leftField, resistance, IrRange, "", "", "Enter a number"],
      typeof(string), null!, CultureInfo.InvariantCulture);
    Assert.Equal(expected, actual);
  }

  [Theory]
  [InlineData(700, "0.1", "60", "10", "700", true)]
  [InlineData(700, "0.1", "60", "10", "701", false)]
  [InlineData(700, "0.1", "60", "10", "702", false)]
  [InlineData(1000, "0.1", "60", "10", "702", true)]
  [InlineData(1000, "0.1", "60", "10", "1000", true)]
  [InlineData(1000, "0.1", "60", "10", "1001", false)]
  [InlineData(1000, "", "60", "10", "1000", false)]
  [InlineData(1000, "0.1", "61", "10", "1000", false)]
  [InlineData(1000, "0.1", "60", "10.1", "1000", false)]
  public void PiTestChecksSeparateCurrentTimeRampAndDeviceVoltage(int maxVoltage, string current,
    string time, string ramp, string voltage, bool canStart)
  {
    var fields = MeasurementInputRequirements.FirstPoint | MeasurementInputRequirements.LastPoint |
      MeasurementInputRequirements.Electrical | MeasurementInputRequirements.Time |
      MeasurementInputRequirements.RampTime | MeasurementInputRequirements.Voltage;
    var deviceRange = new VoltageRange { MinVoltage = 50, MaxVoltage = maxVoltage, Step = 2 };
    var actual = new RequiredMeasurementFieldsConverter().Convert(
      ["1.1.1", "1.1.2", current, time, voltage, ramp, deviceRange],
      typeof(bool), (fields, (MeasurementTypeCommand?)null), CultureInfo.InvariantCulture);
    Assert.Equal(canStart, actual);
  }

  [Theory]
  [InlineData("250", "0.1", true)]
  [InlineData("251", "0.1", false)]
  [InlineData("252", "0.09", false)]
  [InlineData("652", "0.1", false)]
  public void StartInPiChecksVoltageStepRampAndMetrologyLimit(string voltage, string ramp, bool canStart)
  {
    var fields = MeasurementInputRequirements.FirstPoint | MeasurementInputRequirements.LastPoint |
      MeasurementInputRequirements.Electrical | MeasurementInputRequirements.Time | MeasurementInputRequirements.RampTime;
    var acRange = new VoltageRange { MinVoltage = 50, MaxVoltage = 700, Step = 2 };
    var actual = new RequiredMeasurementFieldsConverter().Convert(
      ["1.1.1", "1.1.2", voltage, "1", "", ramp, acRange],
      typeof(bool), (fields, (MeasurementTypeCommand?)MeasurementTypeCommand.PI_ACW), CultureInfo.InvariantCulture);
    Assert.Equal(canStart, actual);
  }
}
