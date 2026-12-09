using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace Ask.Core.Shared.DTO.Protocol
{
  /// <summary>
  /// Модель сообщения.
  /// </summary>
  public class ShowMessageModel : INotifyPropertyChanged
  {
    /// <summary>
    /// Перечисление, определяющее тип сообщения для вывода или логирования.
    /// Используется для обозначения информационных сообщений, успешных операций и ошибок.
    /// </summary>
    public enum MessageType
    {
      /// <summary>
      /// Информационное сообщение, отображающее одиночную команду из программы контроля.
      /// </summary>
      Command,

      /// <summary>
      /// Информационное сообщение, отображающее блок команд из программы контроля.
      /// </summary>
      CommandBlock,

      /// <summary>
      /// Информационное сообщение, не содержащее ошибок или предупреждений.
      /// Используется для отображения общих сведений о ходе работы программы.
      /// </summary>
      Info,

      /// <summary>
      /// Сообщение об успешном завершении операции.
      /// Используется для уведомления пользователя о том, что действие выполнено корректно.
      /// </summary>
      Success,

      /// <summary>
      /// Сообщение об ошибке, возникшей в процессе выполнения.
      /// Используется для информирования пользователя о возникновении проблем или некорректных действий.
      /// </summary>
      Error,

      /// <summary>
      /// Ожидаемый ответ устройства не получен; результат проверки не определён.
      /// </summary>
      NoResponse
    }

    /// <summary>
    /// Сообщение и цвет для успешного выполнения.
    /// </summary>
    static public (string Title, Color TitleColor) SuccessMessage =>
      ("НОРМА", GetResourceColor("TestsProtocolMessageSuccesForeground", Colors.Green));

    /// <summary>
    /// Сообщение и цвет для ошибки.
    /// </summary>
    static public (string Title, Color TitleColor) ErrorMessage =>
      ("БРАК", GetResourceColor("TestsProtocolMessageErrorForeground", Colors.Red));

    /// <summary>
    /// Признак режима измерения.
    /// </summary>
    private bool _isMeasurement = false;

    /// <summary>
    /// Возвращает или задаёт признак режима измерения.
    /// </summary>
    public bool IsMeasurement
    {
      get => _isMeasurement;
      set => _isMeasurement = value;
    }

    private Color? _headerBackgroundColor;
    public Color? HeaderBackgroundColor
    {
      get => _headerBackgroundColor;
      set
      {
        if (_headerBackgroundColor != value)
        {
          _headerBackgroundColor = value;
          OnPropertyChanged();
        }
      }
    }

    /// <summary>
    /// Получает или задает заголовок сообщения.
    /// </summary>
    public string Header { get; set; }

    /// <summary>
    /// Получает или задает текст сообщения.
    /// </summary>
    public string Message { get; set; }

    public string Time { get; set; }
    public string Debug { get; set; }

    /// <summary>
    /// Источник записи, сохраняемый для последующего диагностического просмотра под root.
    /// </summary>
    public string? DiagnosticSource { get; set; }

    /// <summary>
    /// Получает или задает цвет заголовка сообщения.
    /// </summary>
    public Color? HeaderColor { get; set; }

    /// <summary>
    /// Получает или задает цвет текста сообщения.
    /// </summary>
    public Color? MessageColor { get; set; }

    /// <summary>
    /// Цвет отображения времени сообщения.
    /// </summary>
    public Color? TimeColor { get; set; }

    /// <summary>
    /// Получает или задает значение, указывающее, является ли сообщение ошибкой выполнения.
    /// </summary>
    public bool ExecutionError { get; set; }

    /// <summary>
    /// Текст ошибки для итогового заключения.
    /// <see langword="null"/> — использовать текст сообщения;
    /// пустая строка — не добавлять сообщение в заключение.
    /// </summary>
    public string? ExecutionErrorMessage { get; set; }

    /// <summary>
    /// Получает или задает значение, указывающее, можно ли удалять сообщение.
    /// </summary>
    public bool CanBeDeleted { get; set; }

    /// <summary>
    /// Показывает, связано ли сообщение с устройством.
    /// True — сообщение от устройства или касается его работы; 
    /// False — общее информационное сообщение.
    /// </summary>
    public bool IsDeviceMessage { get; set; }

    /// <summary>
    /// Признак заголовка начала выполнения команды программы контроля.
    /// Используется пошаговым режимом F10, чтобы останавливаться
    /// только на старте следующей команды.
    /// </summary>
    public bool IsControlProgramCommandHeader { get; set; }

    /// <summary>
    /// Признак явной контрольной точки пошагового режима.
    /// Используется сценариями без команд программы контроля, например самоконтролем.
    /// </summary>
    public bool IsStepModeCheckpoint { get; set; }

    /// <summary>
    /// Признак отображения всей записи цветом успешного результата.
    /// </summary>
    public bool UseSuccessColorForEntireMessage { get; set; }

    /// <summary>
    /// Итоговый результат выполнения команды протокола.
    /// <see langword="null"/> означает, что команда ещё не завершена
    /// или результат для неё не определён.
    /// </summary>
    public bool? CommandExecutionHasErrors { get; set; }

    public event PropertyChangedEventHandler? PropertyChanged;
    protected virtual void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
      PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }

    /// <summary>
    /// Размер табуляции перед строкой.
    /// </summary>
    public int IndentLevel { get; set; }

    private MessageType? status = MessageType.Info;
    public MessageType? Status
    {
      get
      {
        return status;
      }
      set
      {
        status = value;
        switch (status)
        {
          case MessageType.Success:
            MessageColor ??= SuccessMessage.TitleColor;
            break;

          case MessageType.Error:
            MessageColor ??= ErrorMessage.TitleColor;
            break;

          case MessageType.Command:
            try
            {
              if (System.Windows.Application.Current != null)
              {
                System.Windows.Application.Current.Dispatcher.Invoke(() =>
                {
                  if (System.Windows.Application.Current?.Resources["YellowColorSolidColorBrush"] is SolidColorBrush brush)
                  {
                    MessageColor = brush.Color;
                  }
                });
              }
            }
            catch (Exception)
            {

            }
            break;
        }
      }
    }

    /// <summary>
    /// Инициализирует новый экземпляр класса <see cref="ShowMessageModel"/>.
    /// </summary>
    public ShowMessageModel()
    {
      ExecutionError = false;
      CanBeDeleted = false;
      IsDeviceMessage = false;
      IsControlProgramCommandHeader = false;
      IsStepModeCheckpoint = false;
      UseSuccessColorForEntireMessage = false;
      CommandExecutionHasErrors = null;
      IndentLevel = 0;
      IsMeasurement = false;

      try
      {
        if (Application.Current is { } application)
        {
          void ApplyThemeColors()
          {
            if (application.Resources["TestsProtocolHeaderForeground"] is SolidColorBrush header)
              HeaderColor = header.Color;
            if (application.Resources["TestsProtocolMessageForeground"] is SolidColorBrush message)
              MessageColor = message.Color;
            if (application.Resources["TestsProtocolTimeForeground"] is SolidColorBrush time)
              TimeColor = time.Color;
          }

          if (application.Dispatcher.CheckAccess())
            ApplyThemeColors();
          else
            application.Dispatcher.Invoke(ApplyThemeColors, DispatcherPriority.Background);
        }
      }
      catch (Exception)
      {

      }
    }

    /// <summary>
    /// Возвращает сообщение вида "Заголовок: Сообщение".
    /// </summary>
    /// <returns>Строковое представление объекта.</returns>
    public override string ToString()
    {
      if (!string.IsNullOrEmpty(Header) && !string.IsNullOrEmpty(Message))
      {
        return Header + ": " + Message;
      }
      else if (!string.IsNullOrEmpty(Header))
      {
        return Header;
      }
      else if (!string.IsNullOrEmpty(Message))
      {
        return Message;
      }
      else
      {
        return null;
      }
    }

    public string GetQualityPrefix()
    {
      if (Status == MessageType.NoResponse)
      {
        return "[СБОЙ ОБМЕНА]";
      }
      if (Status == MessageType.Success)
      {
        return IsMeasurement ? "[НОРМА]" : "[ОК]";
      }
      else if (Status == MessageType.Error)
      {
        return IsMeasurement ? "[БРАК]" : "[ERR]";
      }
      else
      {
        return string.Empty;
      }
    }

    public Color? GetColorMessage()
    {
      if (Status == MessageType.NoResponse)
      {
        return Color.FromRgb(255, 51, 51);
      }
      if (Status == MessageType.Success)
      {
        return SuccessMessage.TitleColor;
      }
      else if (Status == MessageType.Error)
      {
        return ErrorMessage.TitleColor;
      }
      else if (Status == MessageType.Command)
      {
        Color? color = null;
        System.Windows.Application.Current.Dispatcher.Invoke(() =>
        {
          if (System.Windows.Application.Current?.Resources["YellowColorSolidColorBrush"] is SolidColorBrush brush)
          {
            color = brush.Color;
          }
        });

        return color;
      }
      else if (Status == MessageType.CommandBlock)
      {
        Color? color = null;
        System.Windows.Application.Current.Dispatcher.Invoke(() =>
        {
          if (System.Windows.Application.Current?.Resources["LightBlueColorSolidColorBrush"] is SolidColorBrush brush)
          {
            color = brush.Color;
          }
        });

        return color;
      }

      return null;
    }

    private static Color GetResourceColor(string resourceKey, Color fallbackColor)
    {
      if (Application.Current?.Resources[resourceKey] is SolidColorBrush brush)
      {
        return brush.Color;
      }

      return fallbackColor;
    }

    /// <summary>
    /// Инициализирует новый экземпляр класса <see cref="ShowMessageModel"/> с заданными параметрами.
    /// </summary>
    /// <param name="header">Текст заголовка сообщения (по умолчанию null).</param>
    /// <param name="headerColor">Цвет заголовка сообщения (по умолчанию null).</param>
    /// <param name="message">Основной текст сообщения (по умолчанию null).</param>
    /// <param name="messageColor">Цвет основного текста сообщения (по умолчанию null).</param>
    public ShowMessageModel(string? header = null, Color? headerColor = null, string? message = null, string? debug = null, Color? messageColor = null, MessageType? type = MessageType.Info, bool measureResult = false) : this()
    {
      if (headerColor != null)
      {
        HeaderColor = headerColor;
      }

      if (messageColor != null)
      {
        MessageColor = messageColor;
      }

      if (header != null)
      {
        Header = header;
      }

      if (message != null)
      {
        Message = message;
      }

      IsMeasurement = measureResult;

      Status = type;
    }
  }
}
