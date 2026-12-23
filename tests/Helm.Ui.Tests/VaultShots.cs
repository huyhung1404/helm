using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Helm.Core.Ui;
using Helm.Gallery;
using Helm.Modules.Vault.Items;
using Helm.Modules.Vault.Ui;
using Helm.Modules.Vault.ViewModels;

namespace Helm.Ui.Tests;

/// <summary>
/// Pictures of every Vault screen at phone sizes (portrait, landscape, small) for checking the layout by eye. Runs only
/// when HELM_SHOTS names a folder; otherwise it does nothing.
/// </summary>
public sealed class VaultShots
{
    private static readonly (string Name, double W, double H)[] Sizes =
    [
        ("phone", 390, 800), ("small", 340, 640), ("land", 820, 380), ("pc", 1200, 800),
    ];

    [AvaloniaFact]
    public async Task Shoot()
    {
        if (Environment.GetEnvironmentVariable("HELM_SHOTS") is not { Length: > 0 } folder) return;
        Directory.CreateDirectory(folder);
        foreach (var (name, w, h) in Sizes)
        {
            foreach (var stage in new[] { VaultStage.Setup, VaultStage.Locked, VaultStage.Kit, VaultStage.Empty })
                Save(Show(stage, w, h).Window, folder, $"{name}-{stage}");

            var (window, view, app) = Show(VaultStage.Items, w, h);
            Save(window, folder, $"{name}-items");
            app.Items.OpenCommand.Execute(app.Items.Cards.First(c => c.Title == "Gmail"));
            Pump();
            await Settle();
            Save(window, folder, $"{name}-detail-login");
            app.Items.CloseDetailCommand.Execute(null);
            Pump();
            app.Items.OpenCommand.Execute(app.Items.Cards.First(c => c.Title == "Techcombank Visa"));
            Pump();
            await Settle();
            Save(window, folder, $"{name}-detail-card");
            Click(ButtonNamed(view, "Edit"));
            await Settle();
            Save(window, folder, $"{name}-edit-card");
            Sheet.CloseTopmost();
            Pump();
            if (app.Items.Editor is { } ed) await ed.CancelCommand.ExecuteAsync(null);
            await Settle();

            app.Items.CloseDetailCommand.Execute(null);
            Pump();
            Click(ButtonNamed(view, "New item"));
            await Settle();
            Save(window, folder, $"{name}-new");
            if (app.Items.Editor is { } ed2) await ed2.CancelCommand.ExecuteAsync(null);
            await Settle();

            Click(ButtonNamed(view, "Vault settings"));
            await Settle();
            Save(window, folder, $"{name}-settings");
            Sheet.CloseTopmost();
            Pump();
            Click(ButtonNamed(view, "User guide"));
            await Settle();
            Save(window, folder, $"{name}-guide");
            Sheet.CloseTopmost();
            Pump();
            Click(ButtonNamed(view, "Trash"));
            await Settle();
            Save(window, folder, $"{name}-trash");
            window.Close();
        }
    }

    private static (Window Window, VaultView View, VaultAppViewModel App) Show(VaultStage stage, double w, double h)
    {
        var view = (VaultView)VaultDemo.Create(new FakeModule("vault", "Vault"), stage);
        var window = new Window { Content = view, Width = w, Height = h, RequestedThemeVariant = ThemeVariant.Dark };
        window.Show();
        for (var i = 0; i < 20; i++) Pump();
        return (window, view, (VaultAppViewModel)view.DataContext!);
    }

    private static async Task Settle()
    {
        for (var i = 0; i < 10; i++)
        {
            Pump();
            await Task.Delay(40);
        }
    }

    private static void Pump()
    {
        for (var i = 0; i < 4; i++) Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
    }

    private static Button ButtonNamed(Control root, string name) =>
        TopLevel.GetTopLevel(root)!.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => Avalonia.Automation.AutomationProperties.GetName(b) == name && b.IsEffectivelyVisible)
        ?? throw new InvalidOperationException("No button " + name);

    private static void Click(Button button, bool allowMissing = false)
    {
        if (button.Command is { } command && command.CanExecute(button.CommandParameter)) command.Execute(button.CommandParameter);
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Pump();
    }

    private static void Save(Window window, string folder, string name)
    {
        for (var i = 0; i < 30; i++) Pump();
        using var frame = window.CaptureRenderedFrame();
        frame?.Save(Path.Combine(folder, name + ".png"), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
    }
}
