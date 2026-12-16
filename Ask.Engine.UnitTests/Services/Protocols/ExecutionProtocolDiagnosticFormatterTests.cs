using Ask.Core.Services.Protocols;
using Ask.Core.Shared.DTO.Protocol;
using System.Windows.Media;

namespace Ask.Engine.UnitTests.Services.Protocols;

public sealed class ExecutionProtocolDiagnosticFormatterTests
{
  [Fact]
  public void StreamingCompressedProtocol_PreservesRowsColorsAndLogAnchors()
  {
    var messages = Enumerable.Range(1, 2048)
      .Select(index => new ShowMessageModel
      {
        Header = $"Command {index}",
        Message = "Measurement",
        HeaderColor = Colors.CornflowerBlue,
        DiagnosticSource = $"source:{index}"
      })
      .ToArray();
    ExecutionLogEntry[] logs = [new(1, DateTimeOffset.UnixEpoch, "Info", "anchor check")];

    var text = string.Join("\n", ExecutionProtocolDiagnosticFormatter.FormatProtocolForStorage(messages, null, logs));

    Assert.True(ExecutionProtocolDiagnosticFormatter.TryRestoreMessages(text, false, out var clean));
    Assert.Equal(messages.Select(message => message.Header), clean.Select(message => message.Header));
    Assert.All(clean, message => Assert.Equal(Colors.CornflowerBlue, message.HeaderColor));

    Assert.True(ExecutionProtocolDiagnosticFormatter.TryRestoreMessages(text, true, out var diagnostic));
    Assert.Equal(messages.Length + 1, diagnostic.Count);
    Assert.Equal(messages[0].Header, diagnostic[0].Header);
    Assert.Contains("anchor check", diagnostic[2].Debug);
    Assert.Equal(messages[1].Header, diagnostic[1].Header);
    Assert.Equal("source:1", diagnostic[0].DiagnosticSource);
  }
}
