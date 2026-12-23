using Avalonia.Headless;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Helm.Typing;

namespace Helm.Tools.Keyboard.Tests;

/// <summary>Helm Keyboard's page with its real view model over the demo's pretend tool.</summary>
public sealed class KeyboardViewTests
{
    private static (Window Window, KeyboardView View, KeyboardViewModel Vm, IKeyboardTool Tool) Show(KeyboardDemoStage stage, double width = 1200)
    {
        var vm = KeyboardDemo.Model(stage, out var tool);
        var view = new KeyboardView(vm);
        var window = new Window { Content = view, Width = width, Height = 900 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (window, view, vm, tool);
    }

    private static T Named<T>(Visual root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);

    [AvaloniaFact]
    public void Install_and_Remove_follow_the_input_method()
    {
        var (window, _, vm, tool) = Show(KeyboardDemoStage.NotInstalled);
        Assert.True(vm.CanInstall);
        Assert.False(vm.IsInstalled);
        Assert.StartsWith("Not installed.", vm.InstallDescription);

        vm.InstallCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.True(vm.IsInstalled);
        Assert.False(vm.CanInstall);
        Assert.Equal(KeyboardInstallState.Installed, tool.InstallStatus().State);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Clean_up_removes_old_versions_and_names_the_apps_that_keep_the_rest()
    {
        var (window, _, vm, tool) = Show(KeyboardDemoStage.Installed);
        Assert.True(vm.HasOldVersions);
        Assert.Equal("4 old versions of Helm Keyboard are still on this PC", vm.OldVersionsText);

        await vm.CleanUpCommand.ExecuteAsync(null);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal("Removed 2 old versions. 2 are still used by Code, explorer: close them, or restart Windows, then clean up again.", vm.CleanUpResult);
        Assert.Equal(2, tool.InstallStatus().OldVersionsInUse);
        Assert.Equal("2 old versions of Helm Keyboard are still on this PC", vm.OldVersionsText);
        window.Close();
    }

    [Theory]
    [InlineData(0, 0, "Nothing to clean up.")]
    [InlineData(1, 0, "Removed 1 old version.")]
    [InlineData(0, 1, "1 is still used by Code: close them, or restart Windows, then clean up again.")]
    public void A_clean_up_says_what_it_did(int removed, int kept, string said) =>
        Assert.Equal(said, KeyboardViewModel.Describe(new KeyboardCleanUp(removed, kept, kept > 0 ? ["Code"] : [])));

    [AvaloniaFact]
    public void Apps_with_their_own_keyboard_are_listed_and_Forget_removes_one()
    {
        var (window, _, vm, tool) = Show(KeyboardDemoStage.Installed);
        Assert.Equal(4, vm.Apps.Count);
        var facebook = vm.Apps.Single(a => a.Display == "facebook.com");
        Assert.True(facebook.IsSite);

        facebook.Mode = KeyboardMode.Chinese;
        Assert.Equal(KeyboardMode.Chinese, tool.Apps.ModeOf(KeyboardApps.SiteKeyOf("facebook.com")));

        vm.ForgetCommand.Execute(facebook);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(3, vm.Apps.Count);
        window.Close();
    }

    [AvaloniaFact]
    public void A_problem_shows()
    {
        var (window, view, vm, _) = Show(KeyboardDemoStage.Problem);
        Assert.True(vm.HasProblem);
        Assert.Contains(view.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == vm.Problem && t.IsEffectivelyVisible);
        window.Close();
    }

    [AvaloniaFact]
    public void Settings_changed_on_the_page_are_saved()
    {
        var (window, _, vm, tool) = Show(KeyboardDemoStage.Installed);
        vm.Shortcut = SwitchShortcut.RightCtrl;
        vm.SpellCheck = false;
        Assert.Equal(SwitchShortcut.RightCtrl, tool.Settings.Shortcut);
        Assert.False(tool.Settings.SpellCheck);
        window.Close();
    }

    [AvaloniaFact]
    public void A_phone_gets_the_narrow_layout()
    {
        var (window, view, _, _) = Show(KeyboardDemoStage.Installed, width: 390);
        Assert.Contains("narrow", view.Classes);
        Assert.Equal(new Thickness(16, 18, 16, 28), Named<StackPanel>(view, "Page").Margin);
        window.Close();
    }
    [AvaloniaFact]
    public async Task Make_report_needs_a_note_then_lists_the_report()
    {
        var (window, _, vm, tool) = Show(KeyboardDemoStage.Installed, 1200);
        window.Height = 2200;
        Assert.Equal(100, vm.ReportKeys);
        vm.ReportKeys = 1000;
        Assert.Equal(1000, tool.Settings.ReportKeys);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(2, vm.Reports.Count);
        Assert.False(vm.CreateReportCommand.CanExecute(null));

        vm.ReportNote = "Zalo: gõ được ra đươc";
        Assert.True(vm.CreateReportCommand.CanExecute(null));
        await vm.CreateReportCommand.ExecuteAsync(null);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(3, vm.Reports.Count);
        Assert.Equal("Zalo: gõ được ra đươc", vm.Reports[0].Note);
        Assert.Equal("", vm.ReportNote);
        Assert.StartsWith("Saved: 100 typed keys.", vm.ReportResult);
        if (Environment.GetEnvironmentVariable("KEYBOARD_SHOT") is { Length: > 0 } folder)
        {
            Dispatcher.UIThread.RunJobs();
            window.CaptureRenderedFrame()?.Save(Path.Combine(folder, "keyboard-reports.png"), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
        }
        window.Close();
    }

}

/// <summary>The settings of the built-in Helm Keyboard read as the tool's (Helm wrote them camelCase, enums as camelCase strings).</summary>
public sealed class KeyboardSettingsTests
{
    private static readonly System.Text.Json.JsonSerializerOptions HelmLike = new()
    {
        PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase,
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter(System.Text.Json.JsonNamingPolicy.CamelCase) },
    };

    [Theory]
    [InlineData("rightCtrl", SwitchShortcut.RightCtrl)]
    [InlineData("leftCtrlShift", SwitchShortcut.LeftCtrlShift)]
    [InlineData("hotkey", SwitchShortcut.LeftCtrlShift)] // a shortcut of one's own is no longer offered
    public void The_old_settings_file_reads(string shortcut, SwitchShortcut expected)
    {
        var json = $$"""{ "version": 1, "shortcut": "{{shortcut}}", "hotkey": { "modifiers": "ctrl, alt", "key": 75 }, "spellCheck": false, "excludedApps": ["Unity.exe"] }""";
        var settings = System.Text.Json.JsonSerializer.Deserialize<KeyboardSettings>(json, HelmLike)!;
        Assert.Equal(expected, settings.Shortcut);
        Assert.False(settings.SpellCheck);
        Assert.Equal(["Unity.exe"], settings.ExcludedApps);
    }
}
