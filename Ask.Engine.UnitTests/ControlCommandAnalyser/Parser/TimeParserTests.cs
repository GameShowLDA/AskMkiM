using Ask.Engine.ControlCommandAnalyser.Parser.Common.HelperParserParametr;

namespace Ask.Engine.UnitTests.ControlCommandAnalyser.Parser;

public class TimeParserTests
{
  [Theory]
  [InlineData(",10мс", "10")]
  [InlineData(",1000мс", "1000")]
  [InlineData(",99989мс", "99989")]
  [InlineData(",-1мс", "-1")]
  public void ParseTime_AfterCommaWithoutSpace_RecognizesMilliseconds(string input, string expected)
  {
    var (value, unit, remainder) = new TimeParser().ParseTime(input);

    Assert.Equal(expected, value);
    Assert.Equal("мс", unit);
    Assert.Equal(",", remainder);
  }
}
