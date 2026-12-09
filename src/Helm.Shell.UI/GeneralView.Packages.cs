using Avalonia.Controls;
using Avalonia.Interactivity;
using Helm.Core.Ui;
using Helm.Home;

namespace Helm.General;

/// <summary>
/// A tool package's ⋯ menu in General → Tools: its version, an older one to go back to, developer mode, Remove (asks
/// first). A removed tool's menu undoes the removal. What happened shows on the row's second line.
/// </summary>
public partial class GeneralView
{
    private void PackageMenu_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button button || button.DataContext is not HomeTool { Package: { } info } tool
            || DataContext is not GeneralViewModel { Packages: { } packages }) return;
        var menu = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedRight };
        foreach (var item in Items(tool, info, packages)) menu.Items.Add(item);
        menu.ShowAt(button);
    }

    private IEnumerable<Control> Items(HomeTool tool, ToolPackageInfo info, IToolPackages packages)
    {
        if (info.Removed)
        {
            yield return Item(info.Loaded ? "Keep it" : "Install again", () =>
            {
                packages.Restore(info.Id);
                tool.Note = info.Loaded ? null : "Installing again…";
            });
            yield break;
        }

        if (info.Version is { } current)
            yield return new MenuItem { Header = $"Version {current}", IsEnabled = false };
        var older = info.Versions.Where(v => v != info.Version).ToList();
        if (older.Count > 0 && info.Development is null)
        {
            var back = new MenuItem { Header = "Go back to" };
            foreach (var version in older)
                back.Items.Add(Item(version, () =>
                {
                    packages.UseVersion(info.Id, version);
                    tool.Note = $"v{version} from Helm's next start";
                }));
            yield return back;
        }

        if (packages.CanDevelop && info.Development is not null)
            yield return Item("Turn off developer mode", () => _ = packages.TurnOffDevelopmentAsync(info.Id));
        else if (packages.CanDevelop && info.Loaded)
            yield return Item("Develop…", () => _ = DevelopAsync(tool, info, packages));

        yield return new Separator();
        var remove = Item("Remove…", () => _ = RemoveAsync(tool, info, packages));
        remove.Bind(MenuItem.ForegroundProperty, this.GetResourceObservable("HelmDanger"));
        yield return remove;
    }

    private static MenuItem Item(string header, Action act)
    {
        var item = new MenuItem { Header = header };
        item.Click += (_, _) => act();
        return item;
    }

    private async Task RemoveAsync(HomeTool tool, ToolPackageInfo info, IToolPackages packages)
    {
        var dialogs = new GlassDialogs(() => this);
        if (!await dialogs.ConfirmAsync($"Remove {info.Name}?",
                "It stops now and leaves the menu when Helm restarts; what it set up outside Helm is undone. Its data stays, and you can install it again.",
                "Remove").ConfigureAwait(true)) return;
        tool.Note = "Removing…";
        var problem = await packages.RemoveAsync(info.Id).ConfigureAwait(true);
        tool.Note = problem is null ? null : $"Removed, but not everything was undone: {problem}";
    }

    private async Task DevelopAsync(HomeTool tool, ToolPackageInfo info, IToolPackages packages)
    {
        if (TopLevel.GetTopLevel(this) is not { } top) return;
        var dialogs = new GlassDialogs(() => this);
        var said = await packages.DevelopAsync(info.Id, info.Name, top,
            question => dialogs.ConfirmAsync("Turn on developer mode?", question, "Turn on")).ConfigureAwait(true);
        if (said is not null) tool.Note = said;
    }
}
