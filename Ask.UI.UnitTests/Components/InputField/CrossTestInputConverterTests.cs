using Ask.UI.Components.InputField;
using System.Globalization;

namespace Ask.UI.UnitTests.Components.InputField;

public sealed class CrossTestInputConverterTests
{
  [Theory]
  [InlineData("1.6", "1.7", "1,3-7,12", true)]
  [InlineData("1.6", "2.7", " 1, 3 - 7, 350 ", true)]
  [InlineData("1.6", "1.06", "1-350", false)]
  [InlineData("a.6", "1.7", "1-10", false)]
  [InlineData("0.6", "1.7", "1-10", false)]
  [InlineData("1.99999999999999", "1.7", "1-10", false)]
  [InlineData("1.6.1", "1.7", "1-10", false)]
  [InlineData("1.6", "1.7", "7-3", false)]
  [InlineData("1.6", "1.7", "3-3", false)]
  [InlineData("1.6", "1.7", "1,,2", false)]
  [InlineData("1.6", "1.7", "0", false)]
  [InlineData("1.6", "1.7", "351", false)]
  public void StartRequiresTwoDistinctModuleAddressesAndAValidRange(string tested, string tester, string range, bool expected)
  {
    var actual = new CrossTestInputConverter().Convert([tested, tester, range],
      typeof(bool), null!, CultureInfo.InvariantCulture);
    Assert.Equal(expected, actual);
  }

  [Theory]
  [InlineData(false, "1.6.7", "1.7", "")]
  [InlineData(true, "1.6.7", "1.7", "module format")]
  [InlineData(true, "1.6", "01.06", "duplicate")]
  [InlineData(true, "1.6", "1.7", "")]
  public void AddressWarningsAppearOnlyAfterLeavingTheField(bool left, string value, string other, string expected)
  {
    var actual = new CrossTestInputConverter().Convert(
      [left, value, other, "module format", "duplicate"], typeof(string), null!, CultureInfo.InvariantCulture);
    Assert.Equal(expected, actual);
  }

  [Theory]
  [InlineData(false, "3-", "")]
  [InlineData(true, "3-", "range format")]
  [InlineData(true, "1,3-7,12", "")]
  public void RangeWarningUsesTheSameRulesAsStart(bool left, string range, string expected)
  {
    var actual = new CrossTestInputConverter().Convert([left, range, "range format"],
      typeof(string), null!, CultureInfo.InvariantCulture);
    Assert.Equal(expected, actual);
  }
}
