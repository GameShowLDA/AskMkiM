using Ask.Engine.ControlCommandAnalyser.Testing;

namespace Ask.Engine.UnitTests.ControlCommandAnalyser;

public sealed class TranslationTestCatalogTests : IDisposable
{
  private readonly string _root = Directory.CreateTempSubdirectory("ask-apktt-").FullName;


  [Fact]
  public void PeArchiveSeparatesConvertedModelsFromRealPrAfterComment()
  {
    var item = new TranslationTestCase(Guid.NewGuid(), "ПЭ после ПР",
      "10 ОК TEST\n30 РМ Х1/1-4=1.1.1-4\n40 ВШ *4Ш:1*\n50 ПР Ом<20 *Х1/1,Х1/2*Х1/3,Х1/4*\n/**/ 60 ПЭ *Х1/1,Х1/2*Х1/3,Х1/4*\n90 КЦ\n",
      [new("Gen_PeToPrCommandAddedAutomatically", 5, true)],
      ExpectedText: [new(1, "Метка", "60"), new(1, "Ключи", ""), new(1, "Мнемоника модели", "ПР"),
        new(1, "Сообщение от, Ом", "0"), new(1, "Сообщение до, Ом", "80"),
        new(1, "Разобщение от, Ом", "80"), new(1, "Разобщение до, Ом", "∞"),
        new(1, "Схема", "Х1/1,Х1/2 | Х1/3,Х1/4")]);
    TranslationTestCatalog.Save(_root, "ПЭ", [item]);
    var saved = Assert.Single(TranslationTestCatalog.Read(_root, "ПЭ"));
    Assert.Equal(TranslationTestStatus.Passed, TranslationTestCatalog.Run(saved, command: "ПЭ").Status);
    Assert.Equal(TranslationTestStatus.Passed, TranslationTestCatalog.Run(saved with { Source = saved.Source.Replace("Ом<20", "Ом<21") }, command: "ПЭ").Status);
  }

  [Fact]
  public void EhtArchiveDetectsCableChangesWithoutDiagnosticChanges()
  {
    var item = new TranslationTestCase(Guid.NewGuid(), "Сопротивление кабеля",
      "10 ОК TEST\n30 РМ Х1/1-2=1.1.1-2\n40 ВШ *4Ш:1*\n50 ЭТ 0.15Ом, 1<Ом<2, 50мА,99989мс *Х1/1,Х1/2*\n90 КЦ\n", [],
      ExpectedText: [new(1, "Метка", "50"), new(1, "Ключи", ""), new(1, "Нижняя граница, Ом", "1"),
        new(1, "Верхняя граница, Ом", "2"), new(1, "Кабель, Ом", "0.15"), new(1, "Ток, А", "0.05"),
        new(1, "Выдержка, с", "99.989"), new(1, "Схема", "Х1/1,Х1/2")]);
    TranslationTestCatalog.Save(_root, "ЭТ", [item]);
    var saved = Assert.Single(TranslationTestCatalog.Read(_root, "ЭТ"));
    Assert.Equal(TranslationTestStatus.Passed, TranslationTestCatalog.Run(saved, command: "ЭТ").Status);
    var changed = TranslationTestCatalog.Run(saved with { Source = saved.Source.Replace("0.15Ом", "0.16Ом") }, command: "ЭТ");
    Assert.Empty(changed.Diagnostics);
    Assert.Equal(TranslationTestStatus.Mismatch, changed.Status);
  }

  [Theory]
  [InlineData("ПТ", "Выдержка, с", "0.2")]
  [InlineData("ОТ", "Выдержка, с", "0.2")]
  public void BusPointsArchiveKeepsTimingUnitAndPointOrder(string mnemonic, string timerField, string timerValue)
  {
    var item = new TranslationTestCase(Guid.NewGuid(), mnemonic,
      $"10 ОК TEST\n30 РМ Х1/1-2=1.2.1-2\n40 ВШ *4Ш:1*\n50 {mnemonic} 200мс *A2:Х1/2,Х1/1*\n90 КЦ\n", [],
      ExpectedText: [new(1, "Метка", "50"), new(1, "Ключи", ""), new(1, timerField, timerValue),
        new(1, "Шина A2", "Х1/2,Х1/1")]);
    TranslationTestCatalog.Save(_root, mnemonic, [item]);
    var saved = Assert.Single(TranslationTestCatalog.Read(_root, mnemonic));
    Assert.Equal(item.ExpectedText, saved.ExpectedText);
    Assert.Equal(TranslationTestStatus.Passed, TranslationTestCatalog.Run(saved, command: mnemonic).Status);
    var changed = saved with { Source = saved.Source.Replace("Х1/2,Х1/1", "Х1/1,Х1/2") };
    var result = TranslationTestCatalog.Run(changed, command: mnemonic);
    Assert.Empty(result.Diagnostics);
    Assert.Equal(TranslationTestStatus.Mismatch, result.Status);
  }

  [Theory]
  [InlineData("ОС", "360 ОС", "361 ОС")]
  [InlineData("СК", "350 СК *А1,В2*", "350 СК *В2,А1*")]
  public void ResetArchiveDetectsChangesWithoutDiagnostics(string mnemonic, string command, string altered)
  {
    var source = $"10 ОК TEST\n30 РМ Х1/1=1.2.1\n40 ВШ *4Ш:1*\n{command}\n900 КЦ\n";
    TranslationTextField[] fields = mnemonic == "ОС"
      ? [new(1, "Метка", "360"), new(1, "Строка", "4")]
      : [new(1, "Метка", "350"), new(1, "Строка", "4"), new(1, "Ключи", ""), new(1, "Шины", "A1,B2")];
    var item = new TranslationTestCase(Guid.NewGuid(), mnemonic, source, [], ExpectedText: fields);
    TranslationTestCatalog.Save(_root, mnemonic, [item]);
    var saved = Assert.Single(TranslationTestCatalog.Read(_root, mnemonic));
    Assert.Equal(fields, saved.ExpectedText);
    Assert.Equal(TranslationTestStatus.Passed, TranslationTestCatalog.Run(saved, command: mnemonic).Status);
    var result = TranslationTestCatalog.Run(saved with { Source = source.Replace(command, altered) }, command: mnemonic);
    Assert.Empty(result.Diagnostics);
    Assert.Equal(TranslationTestStatus.Mismatch, result.Status);
  }

  [Theory]
  [InlineData("0.5<В<0.7, 5В")]
  [InlineData("500<мВ<700, 5000мВ")]
  public void NeKeepsUnsignedChainBetweenOppositeDirections(string parameters)
  {
    var item = new TranslationTestCase(Guid.NewGuid(), "Смешанное включение",
      $"10 ОК TEST\n30 РМ Х1/1-6=1.2.1-6\n40 ВШ *2Ш:1*\n50 НЭ {parameters} *+Х1/1,Х1/2*Х1/3,Х1/4*-Х1/5,Х1/6*\n90 КЦ\n", [],
      ExpectedText: [new(1, "Метка", "50"), new(1, "Ключи", ""),
        new(1, "Нижняя граница, В", "0.5"), new(1, "Верхняя граница, В", "0.7"),
        new(1, "Рабочее напряжение, В", "5"), new(1, "Схема", "Х1/1,Х1/2 | Х1/3,Х1/4 | Х1/5,Х1/6"),
        new(1, "Знак цепи 1", "+"), new(1, "Знак цепи 2", "Нет"), new(1, "Знак цепи 3", "-")],
      ExpectationReason: "Знак последней цепи не должен перейти на соседнюю.");
    TranslationTestCatalog.Save(_root, "НЭ", [item]);
    var saved = Assert.Single(TranslationTestCatalog.Read(_root, "НЭ"));
    Assert.Equal(item.ExpectedText, saved.ExpectedText);
    Assert.Equal(TranslationTestStatus.Passed, TranslationTestCatalog.Run(saved, command: "НЭ").Status);
    var changed = saved with { Source = saved.Source.Replace("*-Х1/5", "*+Х1/5") };
    var result = TranslationTestCatalog.Run(changed, command: "НЭ");
    Assert.Empty(result.Diagnostics);
    Assert.Equal(TranslationTestStatus.Mismatch, result.Status);
  }

  [Fact]
  public void EndCommandRoundTripsSourcePlacementAndLinkedObject()
  {
    var item = new TranslationTestCase(Guid.NewGuid(), "Конец программы",
      "10 ОК TEST\n30 РМ Ш3/35=1.2.35\n40 ВШ *2Ш:1*\n\n60 КЦ\n", [],
      ExpectedText: [new(1, "Метка", "60"), new(1, "Строка КЦ", "5"), new(1, "Последняя команда", "Да"),
        new(1, "Метка ОК", "10"), new(1, "Строка ОК", "1"), new(1, "Обозначение ОК", "TEST")],
      ExpectationReason: "Проверка привязки к исходной ОК и позиции в тексте.");
    TranslationTestCatalog.Save(_root, "КЦ", [item]);
    var saved = Assert.Single(TranslationTestCatalog.Read(_root, "КЦ"));
    Assert.Equal(item.ExpectedText, saved.ExpectedText);
    Assert.Equal(TranslationTestStatus.Passed, TranslationTestCatalog.Run(saved, command: "КЦ").Status);
    var altered = saved with { Source = saved.Source.Replace("TEST", "OTHER") };
    var result = TranslationTestCatalog.Run(altered, command: "КЦ");
    Assert.Empty(result.Diagnostics);
    Assert.Equal(TranslationTestStatus.Mismatch, result.Status);
  }

  [Fact]
  public void EndCommandCanBeAbsentFromInvalidProgram()
  {
    var item = new TranslationTestCase(Guid.NewGuid(), "Нет КЦ",
      "10 ОК TEST\n30 РМ Ш3/35=1.2.35\n40 ВШ *2Ш:1*\n",
      [new("Gen_MissingRequiredCommand", 1, false), new("Gen_LastMustBeKc", 3, false)], ExpectedText: []);
    Assert.Equal(TranslationTestStatus.Passed, TranslationTestCatalog.Run(item, command: "КЦ").Status);
  }

  [Theory]
  [InlineData("КС", "0.2<кОм<0.22", "0.2<кОм<0.23")]
  [InlineData("ПР", "R=3.3 кОм+-7%, 150мс", "R=3.3 кОм+-7%, 151мс")]
  public void ResistanceArchiveDetectsValueChangesWithoutDiagnostics(string command, string body, string changed)
  {
    TranslationTextField[] bounds = command == "КС"
      ? [new(1, "Нижняя граница, Ом", "200"), new(1, "Верхняя граница, Ом", "220")]
      : [new(1, "Номинал, Ом", "3300"), new(1, "Сообщение от, Ом", "3069"), new(1, "Сообщение до, Ом", "3531"),
        new(1, "Разобщение от, Ом", "3531"), new(1, "Разобщение до, Ом", "∞"), new(1, "Выдержка, с", "0.15")];
    var item = new TranslationTestCase(Guid.NewGuid(), "Сопротивление",
      $"10 ОК TEST\n30 РМ Ш3/35-53=1.2.35-53\n40 ВШ *2Ш:1*\n50 {command} {body} *Ш3/35,Ш3/53*Ш3/36,Ш3/37*\n90 КЦ\n", [],
      ExpectedText: [new(1, "Метка", "50"), new(1, "Ключи", ""), .. bounds, new(1, "Схема", "Ш3/35,Ш3/53 | Ш3/36,Ш3/37")],
      ExpectationReason: "Сравниваются числовые значения, а не исходное написание.");
    TranslationTestCatalog.Save(_root, command, [item]);
    var saved = Assert.Single(TranslationTestCatalog.Read(_root, command));
    Assert.Equal(item.ExpectedText, saved.ExpectedText);
    Assert.Equal(TranslationTestStatus.Passed, TranslationTestCatalog.Run(saved, command: command).Status);
    var altered = saved with { Source = saved.Source.Replace(body, changed) };
    var result = TranslationTestCatalog.Run(altered, command: command);
    Assert.Empty(result.Diagnostics);
    Assert.Equal(TranslationTestStatus.Mismatch, result.Status);
  }

  [Theory]
  [InlineData("1<нФ<2")]
  [InlineData("1000<пФ<2000")]
  [InlineData("0.001<мкФ<0.002")]
  public void IeNormalizesLimitsAndPreservesCommonPoint(string range)
  {
    var item = new TranslationTestCase(Guid.NewGuid(), "Ёмкость",
      $"10 ОК TEST\n30 РМ Х3/35-53=1.2.35-53\n40 ВШ *2Ш:1*\n50 ИЕ Д {range} *Х3/35,Х3/53*\n90 КЦ\n", [],
      ExpectedText: [new(1, "Метка", "50"), new(1, "Ключи", "Д"), new(1, "Единица", "нФ"),
        new(1, "Нижняя граница (< C)", "1"), new(1, "Верхняя граница (C <)", "2"),
        new(1, "Схема", "Х3/35,Х3/53")],
      ExpectationReason: "Преобразование в нФ не должно менять порядок точек.");
    TranslationTestCatalog.Save(_root, "ИЕ", [item]);
    var saved = Assert.Single(TranslationTestCatalog.Read(_root, "ИЕ"));
    Assert.Equal(item.ExpectedText, saved.ExpectedText);
    Assert.Equal(TranslationTestStatus.Passed, TranslationTestCatalog.Run(saved, command: "ИЕ").Status);
    var changed = saved with { Source = saved.Source.Replace("Х3/35,Х3/53", "Х3/53,Х3/35") };
    Assert.Equal(TranslationTestStatus.Mismatch, TranslationTestCatalog.Run(changed, command: "ИЕ").Status);
  }

  [Theory]
  [InlineData("200<пФ<1000")]
  [InlineData("0,2<нФ<1")]
  public void IeAcceptsMinimumLowerCapacity(string range)
  {
    var item = new TranslationTestCase(Guid.NewGuid(), "Минимальная ёмкость",
      $"10 ОК TEST\n30 РМ Х3/35-53=1.2.35-53\n40 ВШ *2Ш:1*\n50 ИЕ {range} *Х3/35,Х3/53*\n90 КЦ\n", [],
      ExpectedText: [new(1, "Метка", "50"), new(1, "Ключи", ""), new(1, "Единица", "нФ"),
        new(1, "Нижняя граница (< C)", "0.2"), new(1, "Верхняя граница (C <)", "1"),
        new(1, "Схема", "Х3/35,Х3/53")]);

    Assert.Equal(TranslationTestStatus.Passed, TranslationTestCatalog.Run(item, command: "ИЕ").Status);
  }

  [Fact]
  public void IeRejectsReversedBoundsWithReferenceMeter()
  {
    var item = new TranslationTestCase(Guid.NewGuid(), "Обратные границы",
      "10 ОК TEST\n30 РМ Х3/35-53=1.2.35-53\n40 ВШ *2Ш:1*\n50 ИЕ 2<нФ<1 *Х3/35,Х3/53*\n90 КЦ\n",
      [new("Ie_CapacityLimitsConflict", 4, false)]);
    Assert.Equal(TranslationTestStatus.Passed, TranslationTestCatalog.Run(item, command: "ИЕ").Status);
  }

  [Theory]
  [InlineData("Д", "", true)]
  [InlineData("", "Ie_TimeRequiresDocumentationKey", false)]
  public void IeAllowsTimeOnlyWithDocumentationKey(string key, string errorCode, bool valid)
  {
    var item = new TranslationTestCase(Guid.NewGuid(), "Выдержка ИЕ",
      $"10 ОК TEST\n30 РМ Х3/35-53=1.2.35-53\n40 ВШ *2Ш:1*\n50 ИЕ {key} 1<нФ<2, 1000мс *Х3/35,Х3/53*\n90 КЦ\n",
      valid ? [] : [new(errorCode, 4, false)],
      ExpectedText: [new(1, "Метка", "50"), new(1, "Ключи", key), new(1, "Единица", "нФ"),
        new(1, "Нижняя граница (< C)", "1"), new(1, "Верхняя граница (C <)", "2"),
        new(1, "Выдержка, с", "1"), new(1, "Схема", "Х3/35,Х3/53")]);

    Assert.Equal(TranslationTestStatus.Passed, TranslationTestCatalog.Run(item, command: "ИЕ").Status);
  }

  [Theory]
  [InlineData("-1мс", "-0.001")]
  [InlineData("0мс", "0")]
  [InlineData("99991мс", "99.991")]
  public void IeRejectsTimeOutsideAllowedRange(string sourceTime, string expectedSeconds)
  {
    var item = new TranslationTestCase(Guid.NewGuid(), "Недопустимая выдержка ИЕ",
      $"10 ОК TEST\n30 РМ Х3/35-53=1.2.35-53\n40 ВШ *2Ш:1*\n50 ИЕ Д 1<нФ<2, {sourceTime} *Х3/35,Х3/53*\n90 КЦ\n",
      [new("Ie_TimeOutOfRange", 4, false)],
      ExpectedText: [new(1, "Метка", "50"), new(1, "Ключи", "Д"), new(1, "Единица", "нФ"),
        new(1, "Нижняя граница (< C)", "1"), new(1, "Верхняя граница (C <)", "2"),
        new(1, "Выдержка, с", expectedSeconds), new(1, "Схема", "Х3/35,Х3/53")]);

    Assert.Equal(TranslationTestStatus.Passed, TranslationTestCatalog.Run(item, command: "ИЕ").Status);
  }

  [Fact]
  public void IeUsesMaximumCapacityWhenUpperLimitIsMissing()
  {
    var item = new TranslationTestCase(Guid.NewGuid(), "Верхняя граница ИЕ по умолчанию",
      "10 ОК TEST\n30 РМ Х3/35-53=1.2.35-53\n40 ВШ *2Ш:1*\n50 ИЕ 1<нФ *Х3/35,Х3/53*\n90 КЦ\n",
      [new("Gen_DefaultResistainceHighLimit", 4, true)],
      ExpectedText: [new(1, "Метка", "50"), new(1, "Ключи", ""), new(1, "Единица", "нФ"),
        new(1, "Нижняя граница (< C)", "1"), new(1, "Верхняя граница (C <)", "100000"),
        new(1, "Схема", "Х3/35,Х3/53")]);

    Assert.Equal(TranslationTestStatus.Passed, TranslationTestCatalog.Run(item, command: "ИЕ").Status);
  }

  [Theory]
  [InlineData("4,12В,100мА,+А2,-В2")]
  [InlineData("04,0.100А,12000мВ,-B2,+A2")]
  public void ViNormalizesUnitsWithoutLosingPolarityOrFastKey(string block)
  {
    var item = new TranslationTestCase(Guid.NewGuid(), "Подключение",
      $"10 ОК TEST\n30 РМ Х1/1=1.2.1\n40 ВШ *4Ш:1*\n50 ВИ Б *{block}*\n90 КЦ\n", [],
      ExpectedText: [new(1, "Метка", "50"), new(1, "Операция", "Подключить"), new(1, "Ключ Б", "Да"),
        new(1, "ПИНТ", "4"), new(1, "Шасси", "1"), new(1, "Устройство", "17"),
        new(1, "Напряжение, В", "12"), new(1, "Ток, А", "0.1"), new(1, "Шина +", "A2"), new(1, "Шина −", "B2")],
      ExpectationReason: "Единицы приводятся к В и А независимо от языка шин.");
    TranslationTestCatalog.Save(_root, "ВИ", [item]);
    var saved = Assert.Single(TranslationTestCatalog.Read(_root, "ВИ"));
    Assert.Equal(item.ExpectedText, saved.ExpectedText);
    Assert.Equal(TranslationTestStatus.Passed, TranslationTestCatalog.Run(saved, command: "ВИ").Status);
    var changed = saved with { Source = saved.Source.Replace("ВИ Б", "ВИ") };
    Assert.Equal(TranslationTestStatus.Mismatch, TranslationTestCatalog.Run(changed, command: "ВИ").Status);
  }

  [Theory]
  [InlineData(7, "0.35В,8мА", null)]
  [InlineData(7, "0.4В,8мА", "Vi_InvalidVoltage")]
  [InlineData(7, "0.35В,10мА", "Vi_InvalidCurrent")]
  [InlineData(8, "1В,1А", "Vi_AmbiguousPowerSupply")]
  [InlineData(9, "1В,1А", "Vi_PowerSupplyNotFound")]
  public void ViUsesReferenceProfile(int pint, string values, string? error)
  {
    var item = new TranslationTestCase(Guid.NewGuid(), "Профиль",
      $"10 ОК TEST\n30 РМ Х1/1=1.2.1\n40 ВШ *4Ш:1*\n50 ВИ *{pint},{values}*\n90 КЦ\n",
      error == null ? [] : [new(error, 4, false)]);
    Assert.Equal(TranslationTestStatus.Passed, TranslationTestCatalog.Run(item, command: "ВИ").Status);
  }

  [Theory]
  [InlineData("31 ВШ *2Ш:1*\n", false)]
  [InlineData("", true)]
  public void VshSnapshotDistinguishesAutomaticStructure(string body, bool automatic)
  {
    var item = new TranslationTestCase(Guid.NewGuid(), "Источник ВШ",
      $"10 ОК TEST\n30 РМ Х1/1=1.2.1\n{body}90 КЦ\n",
      automatic ? [new("Gen_VshCommandAddedAutomatically", 2, true)] : [],
      ExpectedText: [new(1, "Метка", "31"), new(1, "Источник", automatic ? "Автоматически" : "Программа"),
        new(1, "2Ш", automatic ? "Без разрешения оборудования" : "1")],
      ExpectationReason: "Одинаковая метка не означает одинаковое происхождение.");
    TranslationTestCatalog.Save(_root, "ВШ", [item]);
    var saved = Assert.Single(TranslationTestCatalog.Read(_root, "ВШ"));
    Assert.Equal(item.ExpectedText, saved.ExpectedText);
    Assert.Equal(TranslationTestStatus.Passed, TranslationTestCatalog.Run(saved, command: "ВШ").Status);
    var wrong = saved with { ExpectedText = [.. item.ExpectedText!.Take(2), new(1, "2Ш", "2")] };
    Assert.Equal(TranslationTestStatus.Mismatch, TranslationTestCatalog.Run(wrong, command: "ВШ").Status);
  }

  [Fact]
  public void CuTextSnapshotRoundTripsAndChecksConditionalQuestion()
  {
    const string source = "10 ОК CUTEST\n30 РМ X1/1=1.2.1\n40 ЦУ Д \"Статус\" {комментарий}\n  Готово?\n50 УП 90\n90 КЦ\n";
    var item = new TranslationTestCase(Guid.NewGuid(), "Вопрос с УП", source,
      [new("Gen_VshCommandAddedAutomatically", 2, true)],
      ExpectedText: [new(1, "Метка", "40"), new(1, "Тип", "Вопрос с УП"),
        new(1, "Документирование (Д)", "Да"), new(1, "Метка перехода при «Нет»", "90"),
        new(1, "Строка сообщения 1", "\"Статус\""), new(1, "Строка сообщения 2", "  Готово")],
      ExpectationReason: "Проверяется выбор режима вопроса, а не выполнение перехода.");
    TranslationTestCatalog.Save(_root, "ЦУ", [item]);
    var saved = Assert.Single(TranslationTestCatalog.Read(_root, "ЦУ"));
    Assert.Equal(item.ExpectedText, saved.ExpectedText);
    Assert.Equal(item.ExpectationReason, saved.ExpectationReason);
    Assert.Equal(TranslationTestStatus.Passed, TranslationTestCatalog.Run(saved, command: "ЦУ").Status);
    var changed = saved with { Source = source.Replace("50 УП 90", "50 БП 90") };
    Assert.Equal(TranslationTestStatus.Mismatch, TranslationTestCatalog.Run(changed, command: "ЦУ").Status);
  }

  [Fact]
  public void CuInformationDoesNotTreatLaterDocumentationMarkerAsAKey()
  {
    const string source = "10 ОК CUTEST\n30 РМ X1/1=1.2.1\n40 ЦУ Текст Д внутри\n90 КЦ";
    var item = new TranslationTestCase(Guid.NewGuid(), "Д внутри текста", source,
      ExpectedText: [new(1, "Метка", "40"), new(1, "Тип", "Сообщение"),
        new(1, "Документирование (Д)", "Нет"), new(1, "Строка сообщения 1", "Текст Д внутри")]);
    Assert.Equal(TranslationTestStatus.Passed, TranslationTestCatalog.Run(item, command: "ЦУ").Status);
  }

  [Fact]
  public void OkTextFieldsAndReasonRoundTripAndDetectLostDocumentData()
  {
    const string source = "10 ОК OKTEST * Кабель\n ОПК=ДОК.01 * Изм 2\n КД=РД.01\n КД=РД.02 * №2\n ЗАКАЗ=095\n20 СП Схема\n30 РМ Х1/1=1.2.1\n90 КЦ\n";
    var item = new TranslationTestCase(Guid.NewGuid(), "ОК: учётные поля", source,
      [new("Gen_VshCommandAddedAutomatically", 7, true)],
      ExpectedText: [new(1, "Метка", "10"), new(1, "Обозначение", "OKTEST"), new(1, "Наименование", "Кабель"),
        new(1, "ОПК", "ДОК.01"), new(1, "Изменение ОПК", "Изм 2"), new(1, "Заказ", "095"),
        new(1, "КД 1", "РД.01"), new(1, "КД 2", "РД.02"), new(1, "Извещение КД 2", "№2")],
      ExpectationReason: "Номера КД и извещения хранятся отдельно.");
    TranslationTestCatalog.Save(_root, "ОК", [item]);
    var loaded = Assert.Single(TranslationTestCatalog.Read(_root, "ОК"));
    Assert.Equal(item.ExpectationReason, loaded.ExpectationReason);
    Assert.Equal(item.ExpectedText, loaded.ExpectedText);
    Assert.Equal(TranslationTestStatus.Passed, TranslationTestCatalog.Run(loaded, command: "ОК").Status);
    var wrong = loaded with { ExpectedText = loaded.ExpectedText![..^1] };
    Assert.Equal(TranslationTestStatus.Mismatch, TranslationTestCatalog.Run(wrong, command: "ОК").Status);
  }

  [Fact]
  public void SpTextFieldsPreserveIndentedLinesWithoutTakingNextCommand()
  {
    const string source = "10 ОК SPTEST * Кабель\n20 СП Подключение // не часть схемы\n  К1=СТ01\n30 РМ Х1/1=1.2.1\n90 КЦ\n";
    var item = new TranslationTestCase(Guid.NewGuid(), "СП: строки схемы", source,
      [new("Gen_VshCommandAddedAutomatically", 4, true)],
      ExpectedText: [new(1, "Метка", "20"), new(1, "Строка схемы 1", "Подключение"),
        new(1, "Строка схемы 2", "  К1=СТ01")]);
    TranslationTestCatalog.Save(_root, "СП", [item]);
    var loaded = Assert.Single(TranslationTestCatalog.Read(_root, "СП"));
    Assert.Equal(TranslationTestStatus.Passed, TranslationTestCatalog.Run(loaded, command: "СП").Status);
    var changed = loaded with { Source = source.Replace("К1=СТ01", "К2=СТ01") };
    var result = TranslationTestCatalog.Run(changed, command: "СП");
    Assert.Equal(TranslationTestStatus.Mismatch, result.Status);
    Assert.Equal(item.Expected, TranslationTestCatalog.ToExpected(result.Diagnostics));
  }

  [Fact]
  public void MissingTextExpectationDoesNotMakeScenarioPass()
  {
    var item = new TranslationTestCase(Guid.NewGuid(), "СП", "10 ОК OBJ\n20 СП Кабели\n90 КЦ",
      ExpectationReason: "Пояснение само по себе не является эталоном.");
    var actual = TranslationTestCatalog.Run(item, command: "СП");
    Assert.Equal(TranslationTestStatus.NoExpectation, actual.Status);
    Assert.Contains(actual.TextFields!, f => f.Value == "Кабели");
  }

  [Fact]
  public void PreservesSourceAndExpectationSeparatelyFromNormalArchives()
  {
    var test = new TranslationTestCase(Guid.NewGuid(), "Две метки", "125 БП 80 310",
      [new("Bp_MultipleTargetLabels", 1, false)]);
    TranslationTestCatalog.Save(_root, "БП", [test]);
    Assert.True(File.Exists(Path.Combine(_root, "БП.apktt")));
    Assert.False(File.Exists(Path.Combine(_root, "БП.apkw")));
    var actual = Assert.Single(TranslationTestCatalog.Read(_root, "БП"));
    Assert.Equal(test.Id, actual.Id);
    Assert.Equal(test.Source, actual.Source);
    Assert.Equal(test.Expected, actual.Expected);
    Assert.Empty(TranslationTestCatalog.Read(_root, "РМ"));
    Assert.Throws<ArgumentException>(() => TranslationTestCatalog.Read(_root, "../БП"));
  }

  [Fact]
  public void AnalysisIsNotACompletedTestWithoutAnExpectation()
  {
    var test = new TranslationTestCase(Guid.NewGuid(), "БП", "125 БП 80 310");
    var result = TranslationTestCatalog.Run(test);
    Assert.Equal(TranslationTestStatus.NoExpectation, result.Status);
    Assert.Contains(result.Diagnostics, diagnostic => diagnostic.Code == "Bp_MultipleTargetLabels");
    var expected = TranslationTestCatalog.ToExpected(result.Diagnostics);
    Assert.Equal(TranslationTestStatus.Passed, TranslationTestCatalog.Run(test with { Expected = expected }).Status);
    Assert.Equal(TranslationTestStatus.Mismatch, TranslationTestCatalog.Run(test with { Expected = [] }).Status);
  }

  [Fact]
  public void RmTestRejectsIncorrectAddressEvenWithUnchangedDiagnostics()
  {
    const string source = "10 ОК RMTEST * Автотест РМ\n20 СП Подключение\n30 РМ X1/1-2=1.2.11-12\n90 КЦ\n";
    var item = new TranslationTestCase(Guid.NewGuid(), "Разворачивание двух точек", source, [new("Gen_VshCommandAddedAutomatically", 3, true)],
      [new("X1/1", "1.2.11"), new("X1/2", "1.2.12")]);
    TranslationTestCatalog.Save(_root, "РМ", [item]);
    var roundTrip = Assert.Single(TranslationTestCatalog.Read(_root, "РМ"));
    Assert.Equal(TranslationTestStatus.Passed, TranslationTestCatalog.Run(roundTrip, command: "РМ").Status);
    var wrong = roundTrip with { ExpectedRmPairs = [new("X1/1", "1.2.11"), new("X1/2", "1.2.13")] };
    var result = TranslationTestCatalog.Run(wrong, command: "РМ");
    Assert.Equal(roundTrip.Expected, TranslationTestCatalog.ToExpected(result.Diagnostics));
    Assert.Equal(TranslationTestStatus.Mismatch, result.Status);
  }

  [Fact]
  public void RejectsArchiveWithManifestForAnotherCommand()
  {
    TranslationTestCatalog.Save(_root, "БП", []);
    File.Copy(Path.Combine(_root, "БП.apktt"), Path.Combine(_root, "РМ.apktt"));
    Assert.Throws<InvalidDataException>(() => TranslationTestCatalog.Read(_root, "РМ"));
  }

  [Fact]
  public void SiSnapshotRoundTripsAndDetectsChangedValueWithoutNewDiagnostics()
  {
    const string source = "10 ОК SITEST * Автотест СИ\n20 СП Подключение\n30 РМ Х1/1-2=1.2.1-2\n40 СИ 125В, 20<МОм, 2с *Х1/1*Х1/2*\n90 КЦ\n";
    var item = new TranslationTestCase(Guid.NewGuid(), "СИ: модель", source,
      [new("Gen_VshCommandAddedAutomatically", 3, true)],
      ExpectedSi: [new(125, 20, 2, "", "Х1/1 | Х1/2")]);
    TranslationTestCatalog.Save(_root, "СИ", [item]);
    var roundTrip = Assert.Single(TranslationTestCatalog.Read(_root, "СИ"));
    Assert.Equal(item.ExpectedSi, roundTrip.ExpectedSi);
    Assert.Equal(TranslationTestStatus.Passed, TranslationTestCatalog.Run(roundTrip, command: "СИ").Status);
    var wrong = roundTrip with { ExpectedSi = [new(100, 20, 2, "", "Х1/1 | Х1/2")] };
    Assert.Equal(TranslationTestStatus.Mismatch, TranslationTestCatalog.Run(wrong, command: "СИ").Status);
  }

  [Fact]
  public void SiRejectionExpectationRequiresErrorAtSpecifiedLine()
  {
    const string source = "10 ОК SITEST * Автотест СИ\n20 СП Подключение\n30 РМ Х1/1-2=1.2.1-2\n40 СИ 126В, 20<МОм, 2с *Х1/1*Х1/2*\n90 КЦ\n";
    var item = new TranslationTestCase(Guid.NewGuid(), "СИ: профиль", source, ExpectedErrorLine: 4);
    TranslationTestCatalog.Save(_root, "СИ", [item]);
    var roundTrip = Assert.Single(TranslationTestCatalog.Read(_root, "СИ"));
    Assert.Equal(4, roundTrip.ExpectedErrorLine);
    Assert.Equal(TranslationTestStatus.Passed, TranslationTestCatalog.Run(roundTrip, command: "СИ").Status);
    Assert.Equal(TranslationTestStatus.Mismatch, TranslationTestCatalog.Run(roundTrip with { ExpectedErrorLine = 3 }, command: "СИ").Status);
    Assert.Equal(TranslationTestStatus.Mismatch, TranslationTestCatalog.Run(roundTrip with { Source = source.Replace("126В", "125В") }, command: "СИ").Status);
  }

  [Fact]
  public void PiSnapshotComparesBothStagesAndAlternativeOrderWithoutSelectingVoltage()
  {
    const string source = "10 ОК PITEST * Автотест ПИ\n20 СП Подключение\n30 РМ Х1/1-2=1.2.1-2\n40 ПИ R>20МОм,100В +438В(372В,1000В),1с *Х1/1*Х1/2*\n90 КЦ\n";
    var snapshot = new TranslationPiSnapshot("DCW", null, 1, "", 438, "372;1000", "Х1/1 | Х1/2",
      new TranslationSiSnapshot(100, 20, 5, "", "Х1/1 | Х1/2"));
    var item = new TranslationTestCase(Guid.NewGuid(), "ПИ: обе стадии", source,
      [new("Gen_VshCommandAddedAutomatically", 3, true)], ExpectedPi: [snapshot]);
    TranslationTestCatalog.Save(_root, "ПИ", [item]);
    var roundTrip = Assert.Single(TranslationTestCatalog.Read(_root, "ПИ"));
    var result = TranslationTestCatalog.Run(roundTrip, command: "ПИ");
    Assert.Equal(TranslationTestStatus.Passed, result.Status);
    Assert.Null(Assert.Single(result.Pi!).Voltage);
    Assert.Equal(snapshot, Assert.Single(result.Pi!));

    var reordered = roundTrip with { ExpectedPi = [snapshot with { Alternatives = "1000;372" }] };
    Assert.Equal(TranslationTestStatus.Mismatch, TranslationTestCatalog.Run(reordered, command: "ПИ").Status);
    var wrongInsulation = roundTrip with { ExpectedPi = [snapshot with { Insulation = snapshot.Insulation! with { Resistance = 21 } }] };
    Assert.Equal(TranslationTestStatus.Mismatch, TranslationTestCatalog.Run(wrongInsulation, command: "ПИ").Status);
  }

  [Fact]
  public void BpSnapshotDetectsWrongDestinationDespiteMatchingDiagnostics()
  {
    const string source = "10 ОК BPTEST * Автотест БП\n20 СП Подключение\n30 РМ Х1/1-2=1.2.1-2\n500 ЦУ Назад\n125 БП 500\n130 БП 040\n040 КЦ\n";
    var jumps = new TranslationJumpSnapshot[]
    {
      new("125", "500", 4, "ЦУ", "Backward"),
      new("130", "040", 7, "КЦ", "Forward"),
    };
    var item = new TranslationTestCase(Guid.NewGuid(), "БП: обе цели", source,
      [new("Gen_VshCommandAddedAutomatically", 3, true)], ExpectedBp: jumps);
    TranslationTestCatalog.Save(_root, "БП", [item]);
    var saved = Assert.Single(TranslationTestCatalog.Read(_root, "БП"));
    Assert.Equal(jumps, saved.ExpectedBp);
    Assert.Equal(TranslationTestStatus.Passed, TranslationTestCatalog.Run(saved, command: "БП").Status);

    var wrong = saved with { ExpectedBp = [jumps[0], jumps[1] with { TargetLine = 6 }] };
    var result = TranslationTestCatalog.Run(wrong, command: "БП");
    Assert.Equal(TranslationTestStatus.Mismatch, result.Status);
    Assert.Equal(item.Expected, TranslationTestCatalog.ToExpected(result.Diagnostics));
  }

  [Fact]
  public void BpCanResolveGeneratedVshWithoutClaimingItHasASourceLine()
  {
    const string source = "10 ОК BPTEST * Автотест БП\n20 СП Подключение\n30 РМ Х1/1-2=1.2.1-2\n31 ЦУ Метка занята\n125 БП 32\n310 КЦ\n";
    var item = new TranslationTestCase(Guid.NewGuid(), "БП: автоматически добавленная ВШ", source,
      [new("Gen_VshCommandAddedAutomatically", 3, true)],
      ExpectedBp: [new("125", "32", null, "ВШ", "Backward", GeneratedTarget: true)]);
    Assert.Equal(TranslationTestStatus.Passed, TranslationTestCatalog.Run(item, command: "БП").Status);
  }

  [Fact]
  public void UpSnapshotDistinguishesExactLabelFromNumericExecutionLookup()
  {
    const string source = "10 ОК UPTEST * Автотест УП\n20 СП Подключение\n30 РМ Х1/1-2=1.2.1-2\n002 ЦУ Числовой двойник\n125 УП 02\n02 КЦ\n";
    var exact = new TranslationJumpSnapshot("125", "02", 6, "КЦ", "Forward");
    var numeric = new TranslationJumpSnapshot("125", "02", 4, "ЦУ", "Backward");
    var item = new TranslationTestCase(Guid.NewGuid(), "УП: коллизия меток", source,
      [new("Gen_VshCommandAddedAutomatically", 3, true)], ExpectedUp: [new(exact, numeric)]);
    TranslationTestCatalog.Save(_root, "УП", [item]);
    var saved = Assert.Single(TranslationTestCatalog.Read(_root, "УП"));
    Assert.Equal(item.ExpectedUp, saved.ExpectedUp);
    var result = TranslationTestCatalog.Run(saved, command: "УП");
    Assert.Equal(TranslationTestStatus.Passed, result.Status);
    Assert.Equal(numeric, Assert.Single(result.Up!).ExecutionTarget);

    var strict = saved with { ExpectedUp = [new(exact, exact)] };
    Assert.Equal(TranslationTestStatus.Mismatch, TranslationTestCatalog.Run(strict, command: "УП").Status);
  }

  [Fact]
  public void MalformedUpHeaderDoesNotCrashTargetSnapshot()
  {
    const string source = "10 ОК UPTEST * Автотест УП\n20 СП Подключение\n30 РМ Х1/1-2=1.2.1-2\n125УП 310\n310 КЦ\n";
    var result = TranslationTestCatalog.Run(new TranslationTestCase(Guid.NewGuid(), "Без пробела", source,
      ExpectedErrorLine: 4), command: "УП");
    Assert.NotEqual(TranslationTestStatus.Error, result.Status);
    Assert.Empty(result.Up!);
  }

  public void Dispose() => Directory.Delete(_root, recursive: true);
}
