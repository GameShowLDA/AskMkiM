using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace Ask.UI.Features.Archive.Views
{
  public partial class ArchiveSaveTargetPickerControl : UserControl
  {
    public ArchiveSaveTargetPickerControl()
    {
      InitializeComponent();
      Loaded += (_, _) => ScheduleSelectionFocus();
    }

    public event RoutedEventHandler? CreateArchiveRequested;

    public event RoutedEventHandler? ConfirmRequested;

    public string? SelectedArchivePath => (ArchivesListBox.SelectedItem as ArchiveItem)?.ArchivePath;

    public void Initialize(IReadOnlyList<string> archivePaths, string fileName)
    {
      SourceFileTextBlock.Text = fileName;
      SourceFileTextBlock.ToolTip = fileName;

      ArchivesListBox.Items.Clear();
      foreach (var archivePath in archivePaths)
      {
        ArchivesListBox.Items.Add(new ArchiveItem(archivePath));
      }

      if (ArchivesListBox.Items.Count > 0)
      {
        ArchivesListBox.SelectedIndex = 0;
      }

      UpdateSaveState();
    }

    public void AddArchive(string archivePath)
    {
      var archiveItem = new ArchiveItem(archivePath);
      ArchivesListBox.Items.Add(archiveItem);
      ArchivesListBox.SelectedItem = archiveItem;
      ArchivesListBox.ScrollIntoView(archiveItem);
      UpdateSaveState();
      ScheduleSelectionFocus();
    }

    private void ScheduleSelectionFocus()
    {
      // Wait for the modal window and the selected item container to finish loading.
      _ = Dispatcher.InvokeAsync(() =>
      {
        if (!IsLoaded || !IsVisible)
          return;

        if (ArchivesListBox.SelectedItem is not { } selected)
        {
          CreateArchiveButton.Focus();
          return;
        }

        ArchivesListBox.ScrollIntoView(selected);
        ArchivesListBox.UpdateLayout();
        if (ArchivesListBox.ItemContainerGenerator.ContainerFromItem(selected) is ListBoxItem item)
          item.Focus();
        else
          ArchivesListBox.Focus();
      }, DispatcherPriority.Input);
    }

    private void ArchivesListBox_OnPreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
      if (e.Key != Key.Enter || Keyboard.Modifiers != ModifierKeys.None || !SaveButton.IsEnabled)
        return;

      e.Handled = true;
      ConfirmRequested?.Invoke(this, e);
    }

    private void ArchivesListBox_OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
      UpdateSaveState();
    }

    private void CreateArchiveButton_OnClick(object sender, RoutedEventArgs e)
    {
      CreateArchiveRequested?.Invoke(this, e);
    }

    private void SaveButton_OnClick(object sender, RoutedEventArgs e)
    {
      ConfirmRequested?.Invoke(this, e);
    }

    private void UpdateSaveState()
    {
      SaveButton.IsEnabled = SelectedArchivePath != null;
      EmptyState.Visibility = ArchivesListBox.Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private sealed class ArchiveItem
    {
      public ArchiveItem(string archivePath)
      {
        ArchivePath = archivePath;
        DisplayName = Path.GetFileName(archivePath);
      }

      public string ArchivePath { get; }

      public string DisplayName { get; }

      public override string ToString()
      {
        return DisplayName;
      }
    }
  }
}
