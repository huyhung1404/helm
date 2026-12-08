using Avalonia.Controls;
using Avalonia.Interactivity;

namespace Helm.Tools.Hello;

public partial class HelloView : UserControl
{
    private readonly HelloModel _model;

    public HelloView(HelloModel model)
    {
        _model = model;
        InitializeComponent();
        Where.Text = model.Where;
        Opened.Text = $"Opened {model.Opened()} times on this device";
        CountText.Text = $"Pressed {model.Value} times";
    }

    private void OnPress(object? sender, RoutedEventArgs e) => CountText.Text = $"Pressed {_model.Press()} times";
}
