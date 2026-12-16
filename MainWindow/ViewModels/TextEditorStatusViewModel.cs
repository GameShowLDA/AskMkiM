using System.ComponentModel;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using UI.Controls.TextEditorControl;
using static UI.Controls.StatusBarControl;

namespace MainWindowProgram.ViewModels
{
  /// <summary>
  /// ViewModel для нижней панели редактора.
  /// </summary>
  public class TextEditorStatusViewModel : INotifyPropertyChanged, ICommandProvider, IZoomInput
  {
    private int _line;
    private int _column;
    private int _lineCount;
    private string _encodingName = "UTF-8";
    private TextEditorUI? _zoomEditor;

    public bool ShowZoom => _zoomEditor?.HasPersistentZoom == true;
    public string ZoomPercent => _zoomEditor?.ZoomPercentText ?? "100";

    internal void SetZoomEditor(TextEditorUI? editor)
    {
      if (ReferenceEquals(_zoomEditor, editor)) return;
      if (_zoomEditor != null) _zoomEditor.ZoomPercentChanged -= OnZoomPercentChanged;
      _zoomEditor = editor;
      if (_zoomEditor != null) _zoomEditor.ZoomPercentChanged += OnZoomPercentChanged;
      OnPropertyChanged(nameof(ShowZoom));
      OnPropertyChanged(nameof(ZoomPercent));
    }

    private void OnZoomPercentChanged(object? sender, EventArgs e) => OnPropertyChanged(nameof(ZoomPercent));

    public void ApplyZoom(string text) => _zoomEditor?.ApplyZoomText(text);
    public void FocusZoomEditor() => _zoomEditor?.TextArea.Focus();

    /// <summary>
    /// Номер строки, на которой находдится каретка.
    /// </summary>
    public int Line
    {
      get => _line;
      set { _line = value; OnPropertyChanged(nameof(Line)); }
    }

    /// <summary>
    /// Номер колонки, на которой находится каретка.
    /// </summary>
    public int Column
    {
      get => _column;
      set { _column = value; OnPropertyChanged(nameof(Column)); }
    }

    /// <summary>
    /// Количество строк в открытом документе.
    /// </summary>
    public int LineCount
    {
      get => _lineCount;
      set { _lineCount = value; OnPropertyChanged(nameof(LineCount)); }
    }

    /// <summary>
    /// Название кодировки документа.
    /// </summary>
    public string EncodingName
    {
      get => _encodingName;
      set { _encodingName = value; OnPropertyChanged(nameof(EncodingName)); }
    }

    /// <summary>
    /// Получает активный текстовый редактор.
    /// </summary>
    public Func<TextEditorUI?>? GetActiveEditor { get; set; }

    /// <summary>
    /// Текущая кодировка документа.
    /// </summary>
    public Encoding CurrentEncoding => GetActiveEditor?.Invoke()?.TextEditorModel.Encoding ?? Encoding.UTF8;

    /// <summary>
    /// Команда смены кодировки документа на кодировку, выбранную из списка. 
    /// </summary>
    public ICommand ChangeEncodingCommand { get; }

    /// <summary>
    /// Команда смены кодировки докумена с TF-8 на IBM866(DOS) и обратно.
    /// </summary>
    public ICommand ToggleEncodingCommand { get; }

    /// <summary>
    /// Конструктор, инициализирующий ViewModel нижней панели редактора.
    /// </summary>
    public TextEditorStatusViewModel()
    {
      ChangeEncodingCommand = new ChangeEncodingMouseCommand(this);
      ToggleEncodingCommand = new ToggleEncodingCommandImpl(this);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged(string propertyName) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));

    private static string ReadWithSelectedEncoding(string path, Encoding encoding)
    {
      using var reader = new StreamReader(path, encoding, detectEncodingFromByteOrderMarks: false);
      return reader.ReadToEnd();
    }

    /// <summary>
    /// Команда смены кодировки через контекстное меню по ПКМ.
    /// </summary>
    private class ChangeEncodingMouseCommand : ICommand
    {
      private readonly TextEditorStatusViewModel _viewModel;

      public ChangeEncodingMouseCommand(TextEditorStatusViewModel viewModel)
      {
        _viewModel = viewModel;
      }

      public event EventHandler? CanExecuteChanged;
      public bool CanExecute(object? parameter) => true;

      public void Execute(object? parameter)
      {
        var menu = new ContextMenu();
        menu.Resources.MergedDictionaries.Add(new ResourceDictionary
        {
          Source = new Uri("/AskMkiM;component/Resources/MainMenuStyles.xaml", UriKind.Relative)
        });
        menu.SetResourceReference(FrameworkElement.StyleProperty, "ShellContextMenuStyle");
        var encodings = new[]
        {
        Encoding.UTF8,
        Encoding.Unicode,               // UTF-16 LE
        Encoding.BigEndianUnicode,     // UTF-16 BE
        Encoding.ASCII,
        Encoding.UTF32,
        Encoding.GetEncoding("windows-1251"),   // Кириллица (ANSI)
        Encoding.GetEncoding("windows-1252"),   // Западноевропейская (ANSI)
        Encoding.GetEncoding("iso-8859-1"),     // Latin1
        Encoding.GetEncoding("iso-8859-5"),     // Кириллица (ISO)
        Encoding.GetEncoding("koi8-r"),
        Encoding.GetEncoding("koi8-u"),        // Украинская (КОИ8-U)
        Encoding.GetEncoding("macintosh"),     // Mac Roman
        Encoding.GetEncoding("IBM855"),        // OEM 855
        Encoding.GetEncoding("IBM866"),        // OEM 866
        Encoding.GetEncoding("windows-1251")
        };

        foreach (var enc in encodings)
        {
          var item = new MenuItem { Header = enc.EncodingName, Tag = enc };
          item.Click += (_, _) =>
          {
            var selectedEncoding = (Encoding)item.Tag;

            // Получаем активный редактор
            var editor = _viewModel.GetActiveEditor?.Invoke();
            if (editor == null)
            {
              Message.MessageBoxCustom.Show("Редактор не найден", "Ошибка", MessageBoxButton.OK, image: MessageBoxImage.Error);
              return;
            }

            var path = editor.TextEditorModel.FilePath;
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
              Message.MessageBoxCustom.Show("Файл не найден", "Ошибка", MessageBoxButton.OK, image: MessageBoxImage.Error);
              return;
            }

            try
            {
              string content = ReadWithSelectedEncoding(path, selectedEncoding);
              editor.TextEditorModel.Encoding = selectedEncoding;
              editor.TextEditor.Text = content;
              _viewModel.EncodingName = selectedEncoding.WebName.ToUpperInvariant();
            }
            catch (Exception ex)
            {
              Message.MessageBoxCustom.Show("Ошибка при чтении файла в новой кодировке:\n" + ex.Message,
                              "Ошибка", MessageBoxButton.OK, image: MessageBoxImage.Error);
            }
          };
          menu.Items.Add(item);
        }

        menu.IsOpen = true;
      }

    }

    private class ToggleEncodingCommandImpl : ICommand
    {
      private readonly TextEditorStatusViewModel _viewModel;
      private static readonly Encoding Utf8 = Encoding.UTF8;
      private static readonly Encoding Dos866 = Encoding.GetEncoding("IBM866");

      public ToggleEncodingCommandImpl(TextEditorStatusViewModel viewModel)
      {
        _viewModel = viewModel;
      }

      public event EventHandler? CanExecuteChanged;
      public bool CanExecute(object? parameter) => true;

      public void Execute(object? parameter)
      {
        var editor = _viewModel.GetActiveEditor?.Invoke();
        if (editor == null)
        {
          Message.MessageBoxCustom.Show("Редактор не найден", "Ошибка", MessageBoxButton.OK, image: MessageBoxImage.Error);
          return;
        }

        var newEncoding = editor.TextEditorModel.Encoding?.CodePage == Utf8.CodePage ? Dos866 : Utf8;

        var path = editor.TextEditorModel.FilePath;
        if (string.IsNullOrEmpty(path) || !File.Exists(path))
        {
          Message.MessageBoxCustom.Show("Файл не найден", "Ошибка", MessageBoxButton.OK, image: MessageBoxImage.Error);
          return;
        }

        try
        {
          string content = ReadWithSelectedEncoding(path, newEncoding);
          editor.TextEditorModel.Encoding = newEncoding;
          editor.TextEditor.Text = content;

          _viewModel.EncodingName = newEncoding.WebName.ToUpperInvariant();
        }
        catch (Exception ex)
        {
          Message.MessageBoxCustom.Show("Ошибка при чтении файла в новой кодировке:\n" + ex.Message,
                          "Ошибка", MessageBoxButton.OK, image: MessageBoxImage.Error);
        }
      }
    }
  }
}
