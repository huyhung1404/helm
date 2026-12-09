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
