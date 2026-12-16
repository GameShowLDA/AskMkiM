using Ask.Core.Services.Config.AppSettings;
using Ask.Core.Shared.DTO.Protocol;
using Ask.Protocol.Messages.Extensions;
using Ask.Protocol.Messages.Models;

namespace Ask.UI.UnitTests.Services.Config;

public sealed class ProtocolProgramSourceTests
{
  [Fact]
  public void ReportKeepsWriteOrderAcrossRepeatedCommandsAndMergedResults()
  {
    var model = new ProtocolModel { ProgramName = "test.opk", Designation = "TEST", Number = "1" };
    var firstDoc = new ShowMessageModel(message: "Первая строка\nВторая строка");
    model.AddInformation("110 ЭТ", firstDoc);
    firstDoc.Message = "Изменение после записи";

    var batch = new AlgorithmExecutionResult();
    batch.AddError(new ShowMessageModel(message: "Первая ошибка"));
    var nested = new AlgorithmExecutionResult();
    nested.AddInformation(new ShowMessageModel(message: "Следующая документация"));
    nested.AddInformation(new ShowMessageModel(message: "Вторая ошибка"));
    nested.AddError(new ShowMessageModel(message: "Вторая ошибка"));
    batch.AddRange(nested);
    model.AddResult("110 ЭТ", batch);

    model.AddInformation("40 ЦУ", new ShowMessageModel(message: "После двух ошибок"));
    model.AddInformation("110 ЭТ", new ShowMessageModel(message: "Повтор метки"));
    model.Info.Add("70 ЦУ", [new ShowMessageModel(message: "Старый прямой вызов")]);

    try
    {
      ProtocolModel.SetErrorsTemplate(ProtocolConfig.GetBaseTextErrorsProtocol());
      string text = ProtocolModel.GetProtocolWithErrorsText(model).ReplaceLineEndings("\n");
      var lines = text.Split('\n').Where(line => line.StartsWith("DOC") || line.StartsWith("ERR") || line == "Вторая строка");
      Assert.Equal(new[]
      {
        "DOC 110 ЭТ: Первая строка",
        "Вторая строка",
        "ERR1 110 ЭТ: Первая ошибка",
        "DOC 110 ЭТ: Следующая документация",
        "ERR2 110 ЭТ: Вторая ошибка",
        "DOC 40 ЦУ: После двух ошибок",
        "DOC 110 ЭТ: Повтор метки",
        "DOC 70 ЦУ: Старый прямой вызов",
      }, lines);
      Assert.Contains("не соответствует требованиям КД", text);
      Assert.DoesNotContain("Изменение после записи", text);
      Assert.Equal(2, model.ErrorCount);
      Assert.Equal(6, model.InformationCount);
    }
    finally
    {
      ProtocolModel.SetErrorsTemplate(ProtocolConfig.GetBaseTextErrorsProtocol());
    }
  }

  [Fact]
  public void ExactDeletedHeaderRecoversMultilineDefaultButCustomTextSurvives()
  {
    const string deleted = "Протокол($РЕЖИМ) от $ДАТАпроверки электромонтажа изделия $ОБОЗНАЧЕНИЕ Зав.N $НОМЕРПрограмма проверки: $ПРОГРАММА";
    var saved = ProtocolConfig.GetProtocolModel();
    var settings = ProtocolConfig.GetProtocolModel();
    settings.CleanTextProtocol = deleted;
    settings.CleanTextErrorsProtocol = "Программа проверки: $ПРОГРАММА\n$ЗАКЛЮЧЕНИЕ";
    var model = new ProtocolModel { ProgramName = "test.opk", Mode = "Холостой режим", Designation = "TEST", Number = "1", Executor = "Тестовый исполнитель" };

    try
    {
      ProtocolConfig.SetProtocolModel(settings);
      Assert.Equal(ProtocolConfig.GetBaseTextProtocol(), ProtocolConfig.GetProtocolModel().CleanTextProtocol);
      Assert.Equal("Программа проверки: $ПРОГРАММА\n$ЗАКЛЮЧЕНИЕ", ProtocolConfig.GetCleanTextProtocolError());
      var text = ProtocolModel.GetProtocolText(model).ReplaceLineEndings("\n");
      Assert.Contains("\nпроверки электромонтажа изделия TEST Зав.N 1\n", text);
      Assert.Contains("\nПрограмма проверки: test.opk\n", text);
      Assert.Contains("\n\nЗаключение:", text);
      Assert.Contains("\n\nИсполнитель: ________________ / Тестовый исполнитель", text);
      Assert.Contains("соответствует требованиям КД", text);

      model.CompletionStatus = Ask.Core.Shared.Metadata.Enums.ExecutionEnums.ExecutionCompletionStatus.Interrupted;
      Assert.Contains("Выполнение протокола прервано", ProtocolModel.GetProtocolText(model));
      Assert.DoesNotContain("соответствует требованиям КД", ProtocolModel.GetProtocolText(model));

      settings.CleanTextProtocol = deleted + "\nШаблон пользователя";
      ProtocolConfig.SetProtocolModel(settings);
      Assert.EndsWith("\nШаблон пользователя", ProtocolModel.GetProtocolText(model));
      Assert.Equal(settings.CleanTextProtocol, ProtocolConfig.GetProtocolModel().CleanTextProtocol);
    }
    finally
    {
      ProtocolConfig.SetProtocolModel(saved);
      ProtocolModel.SetTemplate(ProtocolConfig.GetBaseTextProtocol());
      ProtocolModel.SetErrorsTemplate(ProtocolConfig.GetBaseTextErrorsProtocol());
    }
  }

  [Theory]
  [InlineData(null, @"D:\Programs\nr01-pr.acs", @"nr01-pr.acs (D:\Programs\nr01-pr.acs)")]
  [InlineData("Тесты.apkw", @"C:\Temp\nr01-pr_123.acs", "nr01-pr.acs (Тесты.apkw)")]
  [InlineData(null, null, "nr01-pr.acs")]
  [InlineData("", "", "nr01-pr.acs")]
  public void BothProtocolTemplatesIncludeActualSource(string? archiveName, string? path, string expected)
  {
    try
    {
      ProtocolModel.SetTemplate("Программа проверки: $ПРОГРАММА");
      ProtocolModel.SetErrorsTemplate("Программа проверки: $ПРОГРАММА");
      var model = new ProtocolModel
      {
        ProgramName = "nr01-pr.acs", ProgramPath = path!, SourceArchiveName = archiveName, Number = "1"
      };
      Assert.Equal($"Программа проверки: {expected}", ProtocolModel.GetProtocolText(model));
      Assert.Contains($"Программа проверки: {expected}", ProtocolModel.GetProtocolWithErrorsText(model));
      Assert.Equal(path, model.ProgramPath);
      Assert.Equal("nr01-pr.acs", model.ProgramName);
    }
    finally
    {
      ProtocolModel.SetTemplate(ProtocolConfig.GetBaseTextProtocol());
      ProtocolModel.SetErrorsTemplate(ProtocolConfig.GetBaseTextErrorsProtocol());
    }
  }
}
