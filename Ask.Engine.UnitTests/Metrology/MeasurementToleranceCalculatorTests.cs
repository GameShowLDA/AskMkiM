using Ask.Core.Shared.DTO.Protocol;
using Ask.Core.Shared.Interfaces.UiInterfaces;
using Ask.Core.Shared.Metadata.Enums.TranslationEnums.Commands;
using Ask.Core.Shared.Metadata.Static;
using Ask.Engine.UnitTests.TestInfrastructure;
using Ask.Engine.Tests.Metrology.MeasurementSystem;
using Moq;

namespace Ask.Engine.UnitTests.Metrology;

/// <summary>
/// Проверяет безопасный расчёт диапазона метрологического допуска.
/// </summary>
public sealed class MeasurementToleranceCalculatorTests
{
  /// <summary>Проверяет обе включённые границы для режимов с конечным диапазоном.</summary>
  [Theory]
  [InlineData(MeasurementTypeCommand.KC, 1, 10000000)]
  [InlineData(MeasurementTypeCommand.SI, 1, 1000)]
  [InlineData(MeasurementTypeCommand.PR, 1, 1000)]
  [InlineData(MeasurementTypeCommand.EHT, 0.1, 100)]
  [InlineData(MeasurementTypeCommand.PI_DCW, 50, 1000)]
  [InlineData(MeasurementTypeCommand.PI_ACW, 50, 650)]
  public void IsInConfiguredRange_AcceptsBoundsAndRejectsOutsideValues(
    MeasurementTypeCommand command, double minimum, double maximum)
  {
    Assert.True(MeasurementErrorDefaults.IsInConfiguredRange(command, minimum));
    Assert.True(MeasurementErrorDefaults.IsInConfiguredRange(command, maximum));
    Assert.False(MeasurementErrorDefaults.IsInConfiguredRange(command, Math.BitDecrement(minimum)));
    Assert.False(MeasurementErrorDefaults.IsInConfiguredRange(command, Math.BitIncrement(maximum)));
  }

  /// <summary>Проверяет открытый сверху диапазон обоих режимов КН.</summary>
  [Theory]
  [InlineData(MeasurementTypeCommand.KN_DCW)]
  [InlineData(MeasurementTypeCommand.KN_ACW)]
  public void IsInConfiguredRange_Kn_RespectsMinimumWithoutInventingMaximum(MeasurementTypeCommand command)
  {
    Assert.False(MeasurementErrorDefaults.IsInConfiguredRange(command, Math.BitDecrement(0.1)));
    Assert.True(MeasurementErrorDefaults.IsInConfiguredRange(command, 0.1));
    Assert.True(MeasurementErrorDefaults.IsInConfiguredRange(command, 250));
    Assert.False(MeasurementErrorDefaults.IsInConfiguredRange(command, double.PositiveInfinity));
  }

  /// <summary>Проверяет границы диапазона ИЕ и отклонение недопустимых значений до запуска.</summary>
  [Theory]
  [InlineData(10, false)]
  [InlineData(99.99, false)]
  [InlineData(100, true)]
  [InlineData(100000, true)]
  [InlineData(100001, false)]
  [InlineData(double.NaN, false)]
  [InlineData(double.PositiveInfinity, false)]
  public void IsInConfiguredRange_IE_RespectsInclusiveBounds(double value, bool expected) =>
    Assert.Equal(expected, MeasurementErrorDefaults.IsInConfiguredRange(MeasurementTypeCommand.IE, value));

  /// <summary>
  /// Проверяет публикацию ошибки и отсутствие результата для значения вне настроенного диапазона.
  /// </summary>
  [Fact]
  public async Task TryCalculateAsync_ValueBelowConfiguredRange_PublishesErrorAndReturnsNull()
  {
    await WpfTestHost.RunAsync(async () =>
    {
      ShowMessageModel? publishedMessage = null;
      var outputService = CreateOutputService(message => publishedMessage = message);

      var result = await MeasurementToleranceCalculator.TryCalculateAsync(
        MeasurementTypeCommand.EHT,
        0.05,
        outputService.Object);

      Assert.Null(result);
      Assert.NotNull(publishedMessage);
      Assert.Equal("Ошибка расчёта метрологического допуска", publishedMessage.Header);
      Assert.Equal(
        "Не удалось определить диапазон погрешности для команды EHT",
        publishedMessage.Message);
      Assert.Equal(ShowMessageModel.MessageType.Error, publishedMessage.Status);
    });
  }

  /// <summary>
  /// Проверяет возврат рассчитанного допуска без публикации ошибки.
  /// </summary>
  [Fact]
  public async Task TryCalculateAsync_ConfiguredValue_ReturnsToleranceWithoutError()
  {
    var outputService = CreateOutputService(_ => { });

    var result = await MeasurementToleranceCalculator.TryCalculateAsync(
      MeasurementTypeCommand.EHT,
      0.5,
      outputService.Object);

    Assert.NotNull(result);
    Assert.Equal(0.445, result.Value.LowerBound, precision: 10);
    Assert.Equal(0.555, result.Value.UpperBound, precision: 10);
    Assert.Equal(0.055, result.Value.Delta, precision: 10);
    outputService.Verify(
      service => service.ShowMessageAsync(
        It.IsAny<ShowMessageModel>(),
        It.IsAny<bool>(),
        It.IsAny<bool>(),
        It.IsAny<bool>(),
        It.IsAny<bool>(),
        It.IsAny<string>(),
        It.IsAny<string>(),
        It.IsAny<int>()),
      Times.Never());
  }

  private static Mock<IMessageOutputService> CreateOutputService(Action<ShowMessageModel> callback)
  {
    var outputService = new Mock<IMessageOutputService>();
    outputService
      .Setup(service => service.ShowMessageAsync(
        It.IsAny<ShowMessageModel>(),
        It.IsAny<bool>(),
        It.IsAny<bool>(),
        It.IsAny<bool>(),
        It.IsAny<bool>(),
        It.IsAny<string>(),
        It.IsAny<string>(),
        It.IsAny<int>()))
      .Callback<ShowMessageModel, bool, bool, bool, bool, string, string, int>(
        (message, _, _, _, _, _, _, _) => callback(message))
      .Returns(Task.CompletedTask);
    return outputService;
  }
}
