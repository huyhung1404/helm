using Avalonia.Controls;
using Avalonia.Interactivity;

namespace Helm.Tools.ClaudeEnv;

/// <summary>The switch sheet's content (see the XAML).</summary>
public partial class SwitchView : UserControl
{
    private readonly SwitchModel _model;

    public SwitchView() : this(Sample())
    {
    }

    public SwitchView(SwitchModel model)
    {
        DataContext = _model = model;
        InitializeComponent();
        (model.Restart switch { RestartMode.Sessions => Sessions, RestartMode.VsCode => VsCode, _ => NoRestart }).IsChecked = true;
    }

    public event Action? CloseRequested;

    public event Action? EditGroupRequested;

    private static SwitchModel Sample()
    {
        var page = new ClaudeEnvViewModel(new DemoClaudeEnvBackend());
        return new SwitchModel(page.Backend, page.Projects[0]);
    }

    private void Restart_Changed(object? sender, RoutedEventArgs e)
    {
        if (sender is not RadioButton { IsChecked: true } picked) return;
        _model.Restart = picked == Sessions ? RestartMode.Sessions : picked == VsCode ? RestartMode.VsCode : RestartMode.None;
    }

    private async void Switch_Click(object? sender, RoutedEventArgs e) => await _model.RunAsync();

    private void EditGroup_Click(object? sender, RoutedEventArgs e) => EditGroupRequested?.Invoke();

    private void Close_Click(object? sender, RoutedEventArgs e) => CloseRequested?.Invoke();
}
