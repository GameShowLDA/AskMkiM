using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Input;
using System.Windows.Media;

namespace Message
{
  /// <summary>
  /// Логика взаимодействия для MessageBoxCustom.xaml
  /// </summary>
  public partial class MessageBoxCustom : Window
  {
    public MessageBoxResult Result { get; private set; } = MessageBoxResult.None;

    public MessageBoxCustom(MessageBoxButton messageBoxButton, MessageBoxImage image)
    {
      InitializeComponent();
      Loaded += (s, a) => MessageBox_Loaded(messageBoxButton, image);
      TopPanel.PreviewMouseDown += (s, a) =>
      {
        if (a.ChangedButton == MouseButton.Left)
        {
          DragMoveAsync();
        }
      };
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
      base.OnSourceInitialized(e);
      var workArea = GetWorkArea();
      MaxWidth = Math.Min(1280, workArea.Width * 0.94);
      MaxHeight = workArea.Height * 0.9;
      MinWidth = Math.Min(MinWidth, MaxWidth);
      Width = Math.Min(Width, MaxWidth);

      // Box-drawing glyphs convey structure; reflow would change that structure.
      if (!MessageText.Text.Any(character => character is >= '\u2500' and <= '\u257F'))
        return;

      MessageText.FontFamily = new FontFamily("Consolas");
      MessageText.TextWrapping = TextWrapping.NoWrap;
      MessageScroll.HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
      MessageText.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));

      // The extra width covers the icon, margins and vertical scrollbar.
      Width = Math.Clamp(MessageText.DesiredSize.Width + 200, Width, MaxWidth);
    }

    protected override void OnContentRendered(EventArgs e)
    {
      // WPF's startup centering precedes the final SizeToContent layout.
      nint handle = new WindowInteropHelper(this).Handle;
      if (TryGetMonitorInfo(Owner ?? this, out var monitor) && GetWindowRect(handle, out var bounds))
      {
        int x = monitor.WorkLeft + Math.Max(0, (monitor.WorkRight - monitor.WorkLeft - (bounds.Right - bounds.Left)) / 2);
        int y = monitor.WorkTop + Math.Max(0, (monitor.WorkBottom - monitor.WorkTop - (bounds.Bottom - bounds.Top)) / 2);
        const uint noSizeNoZOrderNoActivate = 0x0001 | 0x0004 | 0x0010;
        SetWindowPos(handle, 0, x, y, 0, 0, noSizeNoZOrderNoActivate);
      }

      base.OnContentRendered(e);
    }

    private Size GetWorkArea()
    {
      var relativeWindow = Owner ?? this;
      if (TryGetMonitorInfo(relativeWindow, out var info))
      {
        var dpi = VisualTreeHelper.GetDpi(relativeWindow);
        return new Size((info.WorkRight - info.WorkLeft) / dpi.DpiScaleX,
                        (info.WorkBottom - info.WorkTop) / dpi.DpiScaleY);
      }

      var fallback = SystemParameters.WorkArea;
      return new Size(fallback.Width, fallback.Height);
    }

    private static bool TryGetMonitorInfo(Window window, out MonitorInfo info)
    {
      nint handle = new WindowInteropHelper(window).Handle;
      nint monitor = MonitorFromWindow(handle, 2); // MONITOR_DEFAULTTONEAREST
      info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
      return monitor != 0 && GetMonitorInfo(monitor, ref info);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WindowRect
    {
      public int Left, Top, Right, Bottom;
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(nint window, out WindowRect rect);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(nint window, nint insertAfter, int x, int y, int width, int height, uint flags);

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
      public int Size;
      public int MonitorLeft, MonitorTop, MonitorRight, MonitorBottom;
      public int WorkLeft, WorkTop, WorkRight, WorkBottom;
      public uint Flags;
    }

    [DllImport("user32.dll")]
    private static extern nint MonitorFromWindow(nint window, uint flags);

    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(nint monitor, ref MonitorInfo info);

    private void MessageBox_Loaded(MessageBoxButton messageBoxButton, MessageBoxImage image)
    {
      switch (image)
      {
        case MessageBoxImage.Error:
          var cross = new Icon.CrossIcon { Size = 50 };
          TopPanel.Background = cross.CircleColor;
          BorderWin.BorderBrush = cross.CircleColor;
          Header.Foreground = cross.IconStrokeColor;
          IconContainer.Children.Add(cross);
          break;

        case MessageBoxImage.Warning:
          var warning = new Icon.WarningIcon { Size = 50 };
          TopPanel.Background = warning.CircleColor;
          BorderWin.BorderBrush = warning.CircleColor;
          Header.Foreground = warning.IconStrokeColor;
          IconContainer.Children.Add(warning);
          break;

        case MessageBoxImage.Information:
          var check = new Icon.CheckIcon { Size = 50 };
          TopPanel.Background = check.CircleColor;
          BorderWin.BorderBrush = check.CircleColor;
          Header.Foreground = check.IconStrokeColor;
          IconContainer.Children.Add(check);
          break;

        case MessageBoxImage.Question:
          var question = new Icon.QuestionIcon
          {
            Size = 50,
            CircleColor = FindThemeBrush(
              "MessageBoxQuestionAccentBrush",
              new SolidColorBrush(Color.FromRgb(0x74, 0x53, 0xA6))),
            IconStrokeColor = FindThemeBrush(
              "MessageBoxQuestionForegroundBrush",
              Brushes.White),
          };
          IconContainer.Children.Add(question);
          break;
      }

      VisibleButton(messageBoxButton);
    }

    private Brush FindThemeBrush(string resourceKey, Brush fallback) =>
      TryFindResource(resourceKey) as Brush ?? fallback;

    private void VisibleButton(MessageBoxButton messageBoxButton)
    {
      OkButton.Visibility = Visibility.Collapsed;
      CancelButton.Visibility = Visibility.Collapsed;
      YesButton.Visibility = Visibility.Collapsed;
      NoButton.Visibility = Visibility.Collapsed;
      switch (messageBoxButton)
      {
        case MessageBoxButton.OK:
          OkButtonVisible();
          break;
        case MessageBoxButton.OKCancel:
          OkAndCancelButtonsVisible();
          break;
        case MessageBoxButton.YesNo:
          YesNoButtonsVisible();
          break;
        case MessageBoxButton.YesNoCancel:
          YesNoCancelButtonsVisible();
          break;
      }
    }

    /// <summary>
    /// Асинхронно запускает перетаскивание окна пользователем.
    /// </summary>
    private void DragMoveAsync()
    {
      this.DragMove();
    }

    private void OkButton_PreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
      Result = MessageBoxResult.OK;
      Close();
    }

    private void CancelButton_PreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
      Result = MessageBoxResult.Cancel;
      Close();
    }

    private void YesButton_PreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
      Result = MessageBoxResult.Yes;
      Close();
    }

    private void NoButton_PreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
      Result = MessageBoxResult.No;
      Close();
    }

    public static MessageBoxResult Show(string text = "", string title = "", MessageBoxButton buttons = MessageBoxButton.OK, MessageBoxImage image = MessageBoxImage.None, double? titleFontSize = null)
    {
      return Application.Current.Dispatcher.Invoke(() =>
       {
         var window = new MessageBoxCustom(buttons, image)
         {
           Title = title
         };

         var _mainWindow = Application.Current.MainWindow;
         var previousEffect = _mainWindow?.Effect;
         var previousOpacity = _mainWindow?.Opacity ?? 1.0;

         window.Header.Text = title;
         if (titleFontSize.HasValue)
         {
           window.Header.FontSize = titleFontSize.Value;
         }
         window.MessageText.Text = text;
         if (_mainWindow is { IsVisible: true })
         {
           window.Owner = _mainWindow;
           window.WindowStartupLocation = WindowStartupLocation.CenterOwner;
         }

         try
         {
           if (_mainWindow != null)
           {
             _mainWindow.Effect = new System.Windows.Media.Effects.BlurEffect { Radius = 8 };
             _mainWindow.Opacity = 0.88;
           }

           window.ShowDialog();
           return window.Result;
         }
         finally
         {
           if (_mainWindow != null)
           {
             _mainWindow.Effect = previousEffect;
             _mainWindow.Opacity = previousOpacity;
           }
         }
       });
    }

    private void OkButtonVisible()
    {
      OkButton.Visibility = Visibility.Visible;
    }
    private void OkAndCancelButtonsVisible()
    {
      OkButton.Visibility = Visibility.Visible;
      CancelButton.Visibility = Visibility.Visible;
    }

    private void YesNoCancelButtonsVisible()
    {
      YesButton.Visibility = Visibility.Visible;
      NoButton.Visibility = Visibility.Visible;
      CancelButton.Visibility = Visibility.Visible;
    }

    private void YesNoButtonsVisible()
    {
      YesButton.Visibility = Visibility.Visible;
      NoButton.Visibility = Visibility.Visible;
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
      switch (e.Key)
      {
        case Key.Enter when OkButton.IsVisible:
          OkButton_PreviewMouseDown(null, null);
          break;
        case Key.Escape when CancelButton.IsVisible:
          CancelButton_PreviewMouseDown(null, null);
          break;
        case Key.Y when YesButton.IsVisible:
          YesButton_PreviewMouseDown(null, null);
          break;
        case Key.N when NoButton.IsVisible:
          NoButton_PreviewMouseDown(null, null);
          break;
        case Key.Up when MessageScroll.ScrollableHeight > 0:
          MessageScroll.LineUp();
          break;
        case Key.Down when MessageScroll.ScrollableHeight > 0:
          MessageScroll.LineDown();
          break;
        case Key.PageUp when MessageScroll.ScrollableHeight > 0:
          MessageScroll.PageUp();
          break;
        case Key.PageDown when MessageScroll.ScrollableHeight > 0:
          MessageScroll.PageDown();
          break;
        case Key.Left when MessageScroll.ScrollableWidth > 0:
          MessageScroll.LineLeft();
          break;
        case Key.Right when MessageScroll.ScrollableWidth > 0:
          MessageScroll.LineRight();
          break;
        default:
          base.OnPreviewKeyDown(e);
          return;
      }

      e.Handled = true;
    }
  }
}
