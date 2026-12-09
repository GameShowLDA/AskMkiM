using Ask.Core.Services.Config.Base;
using Ask.Core.Services.EventCore.Events;
using Ask.Core.Services.EventCore.Services;
using Ask.Core.Shared.Metadata.Enums.FileEnums;
using System.Windows.Threading;

namespace UI.Controls.TextEditorControl;

public partial class TextEditorUI
{
  private void InitializeCommandSpacing()
  {
    if (FileType is not (FileType.PK or FileType.PKW))
      return;

    var view = textEditor.TextArea.TextView;
    var spacing = new CommandSpacingGenerator();
    view.ElementGenerators.Add(spacing);

    var refresh = new DispatcherTimer(DispatcherPriority.Background, Dispatcher)
    {
      Interval = TimeSpan.FromMilliseconds(150)
    };

    void Rebuild()
    {
      refresh.Stop();
      spacing.Update(view.Document, UserInterfaceConfig.GetCommandSpacing());
      view.Redraw();
    }

    void OnSpacingChanged(EditorEvents.CommandSpacingChanged _)
    {
      if (Dispatcher.CheckAccess())
        Rebuild();
      else
        Dispatcher.InvokeAsync(() => { if (IsLoaded) Rebuild(); });
    }

    refresh.Tick += (_, _) => Rebuild();
    textEditor.TextChanged += (_, _) =>
    {
      if (!IsLoaded || UserInterfaceConfig.GetCommandSpacing() == 0)
        return;

      refresh.Stop();
      refresh.Start();
    };

    Loaded += (_, _) =>
    {
      EventAggregator.Subscribe<EditorEvents.CommandSpacingChanged>(OnSpacingChanged);
      Rebuild();
    };
    Unloaded += (_, _) =>
    {
      refresh.Stop();
      EventAggregator.Unsubscribe<EditorEvents.CommandSpacingChanged>(OnSpacingChanged);
    };
  }
}
