using Ask.UI.Features.ProtocolNew.Execution;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace Ask.UI.Controls.ProtocolNew;

public partial class ProtocolUI
{
  internal void SetFinalizationStage(ExecutionFinalizationStage stage)
  {
    if (!Dispatcher.CheckAccess())
    {
      _ = Dispatcher.InvokeAsync(() => SetFinalizationStage(stage));
      return;
    }

    if (stage == ExecutionFinalizationStage.None)
    {
      FinalizationBoard.Visibility = Visibility.Collapsed;
      return;
    }

    string resource = stage switch
    {
      ExecutionFinalizationStage.Finishing => "LS_Protocol_Finalization_Finishing",
      ExecutionFinalizationStage.CollectingProtocol => "LS_Protocol_Finalization_Collecting",
      ExecutionFinalizationStage.SavingArchive => "LS_Protocol_Finalization_Saving",
      ExecutionFinalizationStage.ArchiveFailed => "LS_Protocol_Finalization_Failed",
      _ => throw new ArgumentOutOfRangeException(nameof(stage))
    };
    bool failed = stage == ExecutionFinalizationStage.ArchiveFailed;
    if (stage != ExecutionFinalizationStage.Finishing)
      StoppingNotice.Visibility = Visibility.Collapsed;

    FinalizationStatusText.SetBinding(TextBlock.TextProperty,
      new Binding("Value") { Source = FindResource(resource) });
    FinalizationBoard.SetResourceReference(Border.BorderBrushProperty,
      failed ? "NotificationErrorIconBrush" : "ProgressWindowBorderBrush");
    FinalizationProgress.Visibility = failed ? Visibility.Collapsed : Visibility.Visible;
    FinalizationBoard.Visibility = Visibility.Visible;
  }
}
