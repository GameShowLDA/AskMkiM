using System.IO;
using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Ask.UI.Features.Archive.Views;

namespace Ask.UI.UnitTests.Features.Archive;

public sealed class ArchiveSaveTargetPickerTests
{
  [Theory]
  [InlineData("dark")]
  [InlineData("light")]
  public void PickerUsesThemeAndShowsSelectedArchiveAndSourceName(string theme) => InSta(() =>
  {
    var picker = CreatePicker(theme);
    picker.Initialize(["015.apkw", "new_archive.apkw", "nr01-pr.apkw"], "testaskm-nr1.opkw");
    Layout(picker);
    var list = Get<ListBox>(picker, "ArchivesListBox");
    var save = Get<Button>(picker, "SaveButton");
    var selected = Assert.IsType<ListBoxItem>(list.ItemContainerGenerator.ContainerFromIndex(0));
    selected.ApplyTemplate();
    var mark = Assert.IsType<System.Windows.Shapes.Path>(selected.Template.FindName("SelectedMark", selected));
    var card = Get<Border>(picker, "PickerCard");

    Assert.Equal("testaskm-nr1.opkw", Get<TextBlock>(picker, "SourceFileTextBlock").Text);
    Assert.Equal("015.apkw", picker.SelectedArchivePath);
    Assert.Equal(Visibility.Visible, mark.Visibility);
    Assert.True(save.IsDefault && save.IsEnabled);
    Assert.True(Get<Button>(picker, "CancelButton").IsCancel);
    Assert.Same(picker.FindResource("ModernDataGridSurfaceBrush"), card.Background);
    Assert.Same(picker.FindResource("MessageBoxQuestionAccentBrush"), save.Background);
    Assert.NotEqual(Colors.Transparent, Assert.IsType<SolidColorBrush>(card.Background).Color);
    Assert.InRange(picker.ActualHeight, 245, 350);
    var screenshotDirectory = Environment.GetEnvironmentVariable("ASK_ARCHIVE_PICKER_PREVIEW_DIR");
    if (!string.IsNullOrEmpty(screenshotDirectory))
    {
      var bitmap = new RenderTargetBitmap((int)Math.Ceiling(picker.ActualWidth),
        (int)Math.Ceiling(picker.ActualHeight), 96, 96, PixelFormats.Pbgra32);
      bitmap.Render(picker);
      var encoder = new PngBitmapEncoder();
      encoder.Frames.Add(BitmapFrame.Create(bitmap));
      using var stream = File.Create(System.IO.Path.Combine(screenshotDirectory, $"archive-picker-{theme}.png"));
      encoder.Save(stream);
    }
  });

  [Fact]
  public void EmptyPickerEnablesSaveOnlyAfterAnArchiveIsCreated() => InSta(() =>
  {
    var picker = CreatePicker("dark");
    picker.Initialize([], "program.opkw");
    var save = Get<Button>(picker, "SaveButton");
    var empty = Get<TextBlock>(picker, "EmptyState");
    var creates = 0;
    var saves = 0;
    picker.CreateArchiveRequested += (_, _) => creates++;
    picker.ConfirmRequested += (_, _) => saves++;

    Assert.False(save.IsEnabled);
    Assert.Equal(Visibility.Visible, empty.Visibility);
    Get<Button>(picker, "CreateArchiveButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    Assert.Equal(1, creates);
    picker.AddArchive("created.apkw");
    Assert.Equal(Visibility.Collapsed, empty.Visibility);
    Assert.Equal("created.apkw", picker.SelectedArchivePath);
    Assert.True(save.IsEnabled);
    save.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    Assert.Equal(1, saves);
  });

  [Fact]
  public void LongListScrollsWithoutMovingTheActionButtons() => InSta(() =>
  {
    var picker = CreatePicker("light");
    picker.Initialize(Enumerable.Range(1, 30).Select(i => $"{i:00}та_длинное_имя_архива_{new string('a', 100)}.apkw").ToArray(), "program.opkw");
    Layout(picker);
    var list = Get<ListBox>(picker, "ArchivesListBox");
    var scroll = Assert.IsType<ScrollViewer>(list.Template.FindName("PART_ScrollViewer", list)
      ?? FindScrollViewer(list));
    var save = Get<Button>(picker, "SaveButton");
    var actionsPosition = save.TranslatePoint(new Point(), picker);
    Assert.True(scroll.ScrollableHeight > 0);
    Assert.InRange(list.ActualHeight, 100, 208);
    scroll.ScrollToBottom();
    picker.UpdateLayout();
    Assert.Equal(actionsPosition, save.TranslatePoint(new Point(), picker));
  });

  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void OnOpenFocusGoesToTheSelectedRowOrCreateButtonAndEnterInListSaves(bool hasArchives) => InSta(() =>
  {
    var picker = CreatePicker("dark");
    picker.Initialize(hasArchives ? ["first.apkw", "second.apkw", "third.apkw"] : [], "program.opkw");
    var host = new Window { ShowActivated = false, ShowInTaskbar = false, SizeToContent = SizeToContent.WidthAndHeight, Content = picker };
    try
    {
      host.Show();
      host.Dispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
      var list = Get<ListBox>(picker, "ArchivesListBox");
      var expected = hasArchives
        ? Assert.IsType<ListBoxItem>(list.ItemContainerGenerator.ContainerFromIndex(0))
        : (IInputElement)Get<Button>(picker, "CreateArchiveButton");
      Assert.Same(expected, FocusManager.GetFocusedElement(host));

      if (hasArchives)
        list.SelectedIndex = 1;

      string? confirmed = null;
      picker.ConfirmRequested += (_, _) => confirmed = picker.SelectedArchivePath;
      var enter = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(list), 0, Key.Enter)
      {
        RoutedEvent = Keyboard.PreviewKeyDownEvent
      };
      list.RaiseEvent(enter);
      Assert.Equal(hasArchives, enter.Handled);
      Assert.Equal(hasArchives ? "second.apkw" : null, confirmed);
      Assert.True(Get<Button>(picker, "CancelButton").IsCancel);
    }
    finally
    {
      host.Close();
    }
  });

  private static ArchiveSaveTargetPickerControl CreatePicker(string theme)
  {
    var picker = new ArchiveSaveTargetPickerControl();
    picker.Resources.MergedDictionaries.Add(new ResourceDictionary
    {
      Source = new Uri($"/UI;component/Resources/Theme/{theme}.xaml", UriKind.Relative),
    });
    return picker;
  }

  private static ScrollViewer? FindScrollViewer(DependencyObject element)
  {
    for (var i = 0; i < VisualTreeHelper.GetChildrenCount(element); i++)
    {
      var child = VisualTreeHelper.GetChild(element, i);
      if (child is ScrollViewer scroll)
        return scroll;
      if (FindScrollViewer(child) is { } nested)
        return nested;
    }
    return null;
  }

  private static T Get<T>(FrameworkElement parent, string name) where T : FrameworkElement =>
    Assert.IsType<T>(parent.FindName(name));

  private static void Layout(FrameworkElement element)
  {
    element.Measure(new Size(800, 700));
    element.Arrange(new Rect(element.DesiredSize));
    element.UpdateLayout();
  }

  private static void InSta(Action action)
  {
    Exception? failure = null;
    var thread = new Thread(() =>
    {
      try { action(); }
      catch (Exception ex) { failure = ex; }
    }) { IsBackground = true };
    thread.SetApartmentState(ApartmentState.STA);
    thread.Start();
    Assert.True(thread.Join(TimeSpan.FromSeconds(20)));
    if (failure != null)
      ExceptionDispatchInfo.Capture(failure).Throw();
  }
}