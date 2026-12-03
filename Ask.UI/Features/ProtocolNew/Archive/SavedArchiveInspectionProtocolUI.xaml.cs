using Ask.Core.Shared.Metadata.Enums.FileEnums;
using Ask.UI.Controls.TextEditorControl;
using System.Windows;
using System.Windows.Controls;

namespace Ask.UI.Features.ProtocolNew.Archive;

/// <summary>Показывает итоговый протокол из архива запуска.</summary>
public partial class SavedArchiveInspectionProtocolUI : UserControl
{
  public event Action<string>? ExportPdfRequested;

  public SavedArchiveInspectionProtocolUI(string protocolText)
  {
    InitializeComponent();
    InspectionProtocolEditor.SetFileType(FileType.InspectionProtocol);
    InspectionProtocolEditor.WordWrap = true;
    InspectionProtocolEditor.Text = protocolText;
  }

  private async void PrintButton_Click(object sender, RoutedEventArgs e)
  {
    if (!string.IsNullOrWhiteSpace(InspectionProtocolEditor.Text))
      await Ask.UI.Services.Notifications.PrintOperationNotificationService.PrintTextAsync(
        InspectionProtocolEditor.Text,
        "Итоговый протокол");
  }

  private void ExportPdfButton_Click(object sender, RoutedEventArgs e)
  {
    if (!string.IsNullOrWhiteSpace(InspectionProtocolEditor.Text))
      ExportPdfRequested?.Invoke(InspectionProtocolEditor.Text);
  }
}
