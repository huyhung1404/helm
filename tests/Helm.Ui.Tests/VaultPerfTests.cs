using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Helm.Gallery;
using Helm.Modules.Vault.Ui;
using Helm.Modules.Vault.ViewModels;

namespace Helm.Ui.Tests;

/// <summary>How fast the Vault page is with a big vault (500 items): opening, typing a search, switching sections.</summary>
public sealed class VaultPerfTests(ITestOutputHelper output)
{
    private static void Pump()
    {
        for (var i = 0; i < 4; i++) Dispatcher.UIThread.RunJobs();
    }

    private static double Time(Action action)
    {
        var watch = Stopwatch.StartNew();
        action();
        Pump();
        return watch.Elapsed.TotalMilliseconds;
    }

    [AvaloniaFact]
    public void A_big_vault_opens_and_searches_fast()
    {
        var view = (VaultView)VaultDemo.Create(new FakeModule("vault", "Vault"), VaultStage.Many);
        var app = (VaultAppViewModel)view.DataContext!;
        var window = new Window { Width = 390, Height = 800 };
        var open = Time(() =>
        {
            window.Content = view;
            window.Show();
        });
        var items = app.Items;

        var typing = new List<double>();
        foreach (var query in new[] { "s", "sh", "sho", "shop", "shop ", "shop 1", "shop 12" })
            typing.Add(Time(() => items.Search = query));
        var clear = Time(() => items.Search = "");
        var section = Time(() => items.ShowSectionCommand.Execute(items.Sections[2]));
        var back = Time(() => items.ShowSectionCommand.Execute(items.Sections[0]));
        var tick = Time(() => items.TickTotp(DateTimeOffset.UtcNow));
        var visuals = view.GetVisualDescendants().Count();

        output.WriteLine($"cards {items.Cards.Count}, visuals {visuals}");
        output.WriteLine($"open {open:0} ms; typing {string.Join(", ", typing.Select(t => t.ToString("0")))} ms; clear {clear:0}; section {section:0}; back {back:0}; tick {tick:0}");
        // Only the rows in view are built (19,000 visuals before the list was virtualized), and nothing waits on a
        // read of the whole vault per keystroke (2.6 s to clear a search before). Bounds are loose: CI machines are slow.
        Assert.True(visuals < 2500, $"{visuals} visuals");
        Assert.True(open < 10000, $"open {open:0} ms"); // 302 s before: one refresh per record added
        Assert.All(typing.Append(clear).Append(section).Append(back), t => Assert.True(t < 1500, $"{t:0} ms"));
        window.Close();
    }
}
