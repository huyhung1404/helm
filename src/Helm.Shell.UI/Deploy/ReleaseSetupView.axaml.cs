using Avalonia.Controls;
using Helm.Core.Ui;

namespace Helm.Deploy.Ui;

/// <summary>One gate's token card (see the XAML); the grid's strokes go to <see cref="ReleaseSetupModel.DrawnAsync"/>.</summary>
public partial class ReleaseSetupView : UserControl
{
    private IHandInputWatch? _watch;

    public ReleaseSetupView() : this(null!, null)
    {
    }

    public ReleaseSetupView(ReleaseSetupModel model, IHandInputGuard? guard)
    {
        DataContext = model;
        InitializeComponent();
        PortColours.Tint(this);
        if (model is null) return;
        Pattern.Started += (_, _) =>
        {
            _watch?.Dispose();
            _watch = guard?.Watch();
        };
        Pattern.Completed += async (_, dots) =>
        {
            var injected = _watch?.SawInjected == true;
            _watch?.Dispose();
            _watch = null;
            await model.DrawnAsync(dots, injected);
        };
        model.Verdict += (_, right) =>
        {
            if (right)
            {
                Pattern.Clear();
            }
            else
            {
                Pattern.ShowWrong();
            }
        };
        DetachedFromVisualTree += (_, _) => _watch?.Dispose();
    }
}
