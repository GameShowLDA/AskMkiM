using Ask.Core.Shared.DTO.Devices.Base;
using Ask.Core.Shared.Interfaces.UiInterfaces;
using Ask.Core.Shared.Metadata.Static;


namespace Ask.Engine.Tests.Base
{
  /// <summary>
  /// Помощник для валидации данных из InputFieldLightweight внутри ProtocolUI.
  /// </summary>
  public static class UIValidationHelperLightweight
  {
    #region Методы валидации

    /// <summary>
    /// Извлекает и проверяет строки «тестируемого» и «тестирующего» номера и диапазона.
    /// </summary>
    /// <param name="message">Сервис вывода сообщений об ошибках проверки данных.</param>
    /// <param name="inputFieldProvider">Поставщик значений проверяемых полей.</param>
    /// <param name="inputHighlightService">Сервис подсветки полей с некорректными значениями.</param>
    /// <returns>
    /// Задача, возвращающая результат проверки, описание ошибки и нормализованные значения полей.
    /// </returns>
    public static async Task<(bool Success, string Message, DataModel? data)>
        TryValidateAndParseInputAsync(
          IMessageOutputService message,
          IInputFieldProvider inputFieldProvider,
          IInputHighlightService inputHighlightService)
    {
      // 1) Достаём контрол
      IInputFieldAccessor? input = inputFieldProvider.GetInputFieldAccessor();
      if (input == null)
      {
        return (false, "Поле ввода не найдено.", null);
      }

      // 2) Безопасно читаем сырые строки
      var (tested, tester, range) = input.GetValues();

      // 3) Проверка «тестируемого» номера (формат a.b)
      var t1 = tested.Trim();
      if (!CrossTestInputFormat.TryParseModule(t1, out var testedAddress))
      {
        await ValidationMessages.PublishInvalidTestedNumberAsync(message);
        inputHighlightService.HighlightTestedNumber();
        return (false, "Неверный формат 'Номер проверяемого'.", null);
      }

      // 4) Проверка «тестирующего» номера (формат a.b)
      var t2 = tester.Trim();
      if (!CrossTestInputFormat.TryParseModule(t2, out var testerAddress))
      {
        await ValidationMessages.PublishInvalidTesterNumberAsync(message);
        inputHighlightService.HighlightTesterNumber();
        return (false, "Неверный формат 'Номер проверяющего'.", null);
      }

      // 5) Нельзя совпадать
      if (testedAddress == testerAddress)
      {
        await ValidationMessages.PublishDuplicateNumbersAsync(message);
        inputHighlightService.HighlightTestedNumber();
        inputHighlightService.HighlightTesterNumber();
        return (false, "Повтор параметров.", null);
      }

      // 6) Проверка диапазона: не пустая строка и корректный формат
      var rg = range.Trim();
      if (string.IsNullOrEmpty(rg))
      {
        await ValidationMessages.PublishEmptyRangeAsync(message);
        inputHighlightService.HighlightTestRange();
        return (false, "Диапазон не задан.", null);
      }
      if (!CrossTestInputFormat.TryValidateRange(rg, out var invalidSegment))
      {
        var error = $"Допустимы точки от 1 до {CrossTestInputFormat.MaxPoint}, например 1,3-7,12.";
        if (invalidSegment.Length > 0)
          error += $" Неверная часть: '{invalidSegment}'.";

        await ValidationMessages.PublishInvalidRangeAsync(message, error);
        inputHighlightService.HighlightTestRange();
        return (false, "Неверный диапазон.", null);
      }

      DataModel dataModel = new DataModel();
      dataModel.TestedNumber = t1;
      dataModel.TesterNumber = t2;
      dataModel.TestRange = rg;

      MeasurementTestData.SaveModuleTestData(dataModel);

      // 7) Всё ок
      return (true, "OK", dataModel);
    }

    #endregion
  }
}
