using System.Windows;
using System.Windows.Controls;

namespace Ask.UI.Shared.Components.Icons
{
  public partial class MeasurementParameterIcon : UserControl
  {
    public static readonly DependencyProperty KindProperty =
      DependencyProperty.Register(nameof(Kind), typeof(string), typeof(MeasurementParameterIcon), new PropertyMetadata(string.Empty));

    public MeasurementParameterIcon()
    {
      InitializeComponent();
    }

    public string Kind
    {
      get => (string)GetValue(KindProperty);
      set => SetValue(KindProperty, value);
    }
  }
}
