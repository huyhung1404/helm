using Avalonia.Controls;
using Avalonia.Interactivity;

namespace Helm.Tools.Hello;

public partial class HelloView : UserControl
{
    private readonly HelloModel? _model;

    // Avalonia's XAML loader and the designer need a public constructor without parameters; Helm uses the one below.
    public HelloView() => InitializeComponent();

    public HelloView(HelloModel model)
    {
        _model = model;
        InitializeComponent();
        Where.Text = model.Where;
        Opened.Text = $"Opened {model.Opened()} times on this device";
        CountText.Text = $"Pressed {model.Value} times";
    }

    private void OnPress(object? sender, RoutedEventArgs e)
    {
        if (_model is not null) CountText.Text = $"Pressed {_model.Press()} times";
    }
}
