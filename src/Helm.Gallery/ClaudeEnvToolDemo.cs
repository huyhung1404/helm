using Avalonia.Controls;
using Avalonia.Threading;
using Helm.Tools.ClaudeEnv;

namespace Helm.Gallery;

/// <summary>The Env Switch tool's page, and its sheets.</summary>
internal static class ClaudeEnvToolDemo
{
    public static Control Page() => new ClaudeEnvView(new ClaudeEnvViewModel(new DemoClaudeEnvBackend()));

    public static Control Switch() => With((view, model) => view.OpenSwitch(model.Projects[0], "home"));

    public static Control Profiles() => With((view, _) => view.OpenProfiles());

    /// <summary>A group of the user's own, open to change.</summary>
    public static Control Group() => With((view, model) =>
    {
        _ = Grouped(model);
        view.OpenGroup(model.Projects[0].Folder);
    });

    public static Control GroupSwitch() => With((view, model) =>
    {
        _ = Grouped(model);
        view.OpenSwitch(model.Projects[0], "home");
    });

    private static Task Grouped(ClaudeEnvViewModel model)
    {
        var made = model.Backend.SaveGroupAsync(null, "Game", [@"C:\Project\Racing", @"C:\Project\FishJam", @"C:\Project\BeeSmooth"]);
        model.Refresh();
        return made;
    }

    private static Control With(Action<ClaudeEnvView, ClaudeEnvViewModel> open)
    {
        var model = new ClaudeEnvViewModel(new DemoClaudeEnvBackend());
        var view = new ClaudeEnvView(model);
        view.AttachedToVisualTree += (_, _) => Dispatcher.UIThread.Post(() => open(view, model), DispatcherPriority.Background);
        return view;
    }
}
