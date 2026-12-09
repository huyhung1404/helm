using Avalonia;
using Avalonia.Controls;

namespace Helm.Tools.Keyboard;

/// <summary>Helm Keyboard's page (see the .axaml): the tool has no content of its own, so its settings are its page.</summary>
public partial class KeyboardView : UserControl
{
    private const double Narrow = 720;

    /// <summary>For the XAML loader and the previewer only.</summary>
    public KeyboardView() => InitializeComponent();

    public KeyboardView(KeyboardViewModel viewModel)
    {
        DataContext = viewModel;
        InitializeComponent();
        // The excluded apps are saved when the box loses focus, not on every letter.
        ExcludedBox.Text = viewModel.ExcludedApps;
        ExcludedBox.LostFocus += (_, _) => viewModel.ExcludedApps = ExcludedBox.Text ?? "";
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        var narrow = e.NewSize.Width < Narrow;
        Classes.Set("narrow", narrow);
        Page.Margin = narrow ? new Thickness(16, 18, 16, 28) : new Thickness(40, 28, 40, 40);
    }
}
