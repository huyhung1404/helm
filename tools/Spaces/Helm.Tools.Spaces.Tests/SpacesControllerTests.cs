namespace Helm.Tools.Spaces.Tests;

/// <summary>Spaces' logic against a fake desktop: focusing, leaving, new windows, a crash, Alt+Tab.</summary>
public sealed class SpacesControllerTests
{
    private const int Helm = 7;
    private readonly FakeDesktop _desktop = new();
    private readonly FakeDirectory _dir = new();
    private SpacesLocalState _saved = new();

    private SpacesController Start(SpacesLocalState? state = null)
    {
        var c = new SpacesController(_desktop, _dir, state ?? new SpacesLocalState(), s => _saved = Copy(s), Helm);
        c.Recover();
        return c;
    }

    private static SpacesLocalState Copy(SpacesLocalState s) => new()
    {
        Focused = s.Focused,
        Hidden = [.. s.Hidden],
        Members = [.. s.Members],
        LastActive = new(s.LastActive),
        Launches = new(s.Launches),
        Layouts = new(s.Layouts),
        Muted = [.. s.Muted],
    };

    private static WindowRule Code(string folder) => new(folder, AppKind.VsCode, "VS Code", folder, null);

    [Fact]
    public void Open_windows_join_their_space_by_rule()
    {
        _dir.Add("qdc", 1, Code("QDC_Android (Workspace)"));
        var code = _desktop.Open("Code.exe", "a.cs - QDC_Android (Workspace) - Visual Studio Code");
        var other = _desktop.Open("Code.exe", "b.cs - Helm - Visual Studio Code");
        var c = Start();
        Assert.Equal("qdc", c.SpaceOf(code));
        Assert.Null(c.SpaceOf(other));
    }

    [Fact]
    public void Focusing_hides_everything_else_and_leaving_gives_it_back_as_it_was()
    {
        _dir.Add("qdc", 1, Code("QDC"));
        _dir.Shared.Add("Slack.exe");
        var mine = _desktop.Open("Code.exe", "x - QDC - Visual Studio Code");
        var browser = _desktop.Open("msedge.exe", "YouTube");
        var parked = _desktop.Open("notepad.exe", "notes", minimized: true);
        var slack = _desktop.Open("Slack.exe", "Slack");
        var helm = _desktop.Open("Helm.exe", "Helm", pid: Helm);
        var c = Start();

        c.Focus("qdc");
        Assert.True(_desktop.IsShown(mine));
        Assert.False(_desktop.HasButton(browser));
        Assert.True(_desktop.IsMinimized(browser));
        Assert.False(_desktop.HasButton(parked));
        Assert.True(_desktop.IsShown(slack));
        Assert.True(_desktop.IsShown(helm));
        Assert.Equal(mine, _desktop.Front);

        c.Leave();
        Assert.True(_desktop.IsShown(browser));
        Assert.True(_desktop.HasButton(parked));
        Assert.True(_desktop.IsMinimized(parked)); // it was minimized before: it stays so
        Assert.Null(c.Focused);
    }

    [Fact]
    public void Switching_spaces_swaps_their_windows()
    {
        _dir.Add("a", 1, Code("A"));
        _dir.Add("b", 2, Code("B"));
        var a = _desktop.Open("Code.exe", "x - A - Visual Studio Code");
        var b = _desktop.Open("Code.exe", "x - B - Visual Studio Code");
        var c = Start();

        c.Hotkey(1);
        Assert.True(_desktop.IsShown(a));
        Assert.False(_desktop.HasButton(b));

        c.Hotkey(2);
        Assert.True(_desktop.IsShown(b));
        Assert.False(_desktop.HasButton(a));
        Assert.Equal("b", c.Focused);

        c.Hotkey(2); // the focused space's key again: back to plain Windows
        Assert.Null(c.Focused);
        Assert.True(_desktop.IsShown(a) && _desktop.IsShown(b));
    }

    [Fact]
    public void A_window_opened_while_focused_joins_the_focused_space()
    {
        _dir.Add("a", 1, Code("A"));
        _desktop.Open("Code.exe", "x - A - Visual Studio Code");
        var c = Start();
        c.Focus("a");

        var fresh = _desktop.Open("notepad.exe", "todo");
        c.WindowShown(fresh);
        Assert.Equal("a", c.SpaceOf(fresh));
        Assert.True(_desktop.IsShown(fresh));
    }

    [Fact]
    public void A_window_opened_with_no_focus_joins_only_by_rule()
    {
        _dir.Add("a", 1, Code("A"));
        var c = Start();
        var stray = _desktop.Open("notepad.exe", "todo");
        var code = _desktop.Open("Code.exe", "x - A - Visual Studio Code");
        c.WindowShown(stray);
        c.WindowShown(code);
        Assert.Null(c.SpaceOf(stray));
        Assert.Equal("a", c.SpaceOf(code));
    }

    [Fact]
    public void Identifiable_windows_put_in_a_space_are_remembered_by_rule()
    {
        _dir.Add("a", 1);
        var unity = _desktop.Open("Unity.exe", "Bird - Main - Windows, Mac, Linux - Unity 6000.0");
        var c = Start();
        c.AddWindow("a", unity);
        var rule = Assert.Single(_dir.List[0].Windows);
        Assert.Equal(AppKind.Unity, rule.Kind);
        Assert.Equal("Bird", rule.Match);
    }

    [Fact]
    public void After_a_crash_hidden_windows_get_their_buttons_back()
    {
        _dir.Add("a", 1, Code("A"));
        _desktop.Open("Code.exe", "x - A - Visual Studio Code");
        var browser = _desktop.Open("msedge.exe", "YouTube");
        var c = Start();
        c.Focus("a");
        Assert.False(_desktop.HasButton(browser));

        // Helm dies here; the next start reads what was saved.
        var again = Start(_saved);
        Assert.True(_desktop.HasButton(browser));
        Assert.Null(again.Focused);
    }

    [Fact]
    public void Alt_tab_to_a_hidden_window_switches_to_its_space()
    {
        _dir.Add("a", 1, Code("A"));
        _dir.Add("b", 2, Code("B"));
        var a = _desktop.Open("Code.exe", "x - A - Visual Studio Code");
        var b = _desktop.Open("Code.exe", "x - B - Visual Studio Code");
        var c = Start();
        c.Focus("a");

        c.WindowActivated(b);
        Assert.Equal("b", c.Focused);
        Assert.True(_desktop.IsShown(b));
        Assert.False(_desktop.HasButton(a));
    }

    [Fact]
    public void A_space_brings_back_the_window_that_was_last_in_front()
    {
        _dir.Add("a", 1, Code("A"), new WindowRule("u", AppKind.Unity, "Unity", "Bird", null));
        var code = _desktop.Open("Code.exe", "x - A - Visual Studio Code");
        var unity = _desktop.Open("Unity.exe", "Bird - Main - PC - Unity 6");
        var c = Start();
        c.Focus("a");
        c.WindowActivated(code);
        c.Leave();
        _desktop.Front = 0;

        c.Focus("a");
        Assert.Equal(code, _desktop.Front);
        Assert.NotEqual(unity, _desktop.Front);
    }

    [Fact]
    public void A_window_that_gets_a_matching_title_later_joins_and_hides_when_its_space_is_not_focused()
    {
        _dir.Add("a", 1, Code("A"));
        _dir.Add("b", 2, Code("B"));
        _desktop.Open("Code.exe", "x - A - Visual Studio Code");
        var c = Start();
        c.Focus("a");
        var fresh = _desktop.Open("Code.exe", "Visual Studio Code");
        c.WindowShown(fresh); // joins the focused space (no rule matches yet)
        Assert.Equal("a", c.SpaceOf(fresh));
    }

    [Fact]
    public void The_windows_space_shows_everything_in_no_space_and_hides_the_spaces()
    {
        _dir.Add("a", 1, Code("A"));
        _dir.Shared.Add("Slack.exe");
        var code = _desktop.Open("Code.exe", "x - A - Visual Studio Code");
        var browser = _desktop.Open("msedge.exe", "YouTube");
        var slack = _desktop.Open("Slack.exe", "Slack");
        var c = Start();
        c.Focus("a");
        Assert.False(_desktop.HasButton(browser));

        c.Focus(SpacesController.WindowsSpace);
        Assert.True(_desktop.IsShown(browser));
        Assert.False(_desktop.HasButton(code));
        Assert.True(_desktop.IsShown(slack));
        Assert.Equal(browser, Assert.Single(c.WindowsOf(SpacesController.WindowsSpace)).Handle);
    }

    [Fact]
    public void A_window_opened_in_the_windows_space_stays_in_no_space()
    {
        _dir.Add("a", 1, Code("A"));
        var c = Start();
        c.Focus(SpacesController.WindowsSpace);
        var fresh = _desktop.Open("notepad.exe", "todo");
        c.WindowShown(fresh);
        Assert.Null(c.SpaceOf(fresh));
    }

    [Fact]
    public void Alt_tab_to_a_hidden_window_in_no_space_goes_to_the_windows_space()
    {
        _dir.Add("a", 1, Code("A"));
        var code = _desktop.Open("Code.exe", "x - A - Visual Studio Code");
        var browser = _desktop.Open("msedge.exe", "YouTube");
        var c = Start();
        c.Focus("a");
        c.WindowActivated(browser);
        Assert.Equal(SpacesController.WindowsSpace, c.Focused);
        Assert.True(_desktop.IsShown(browser));
        Assert.False(_desktop.HasButton(code));
    }

    [Fact]
    public void An_app_made_always_shown_comes_back_at_once()
    {
        _dir.Add("a", 1, Code("A"));
        _desktop.Open("Code.exe", "x - A - Visual Studio Code");
        var music = _desktop.Open("Spotify.exe", "Spotify");
        var c = Start();
        c.Focus("a");
        Assert.False(_desktop.HasButton(music));
        _dir.Shared.Add("Spotify.exe");
        c.Refresh();
        Assert.True(_desktop.IsShown(music));
    }

    [Fact]
    public void A_space_comes_back_where_its_windows_were_on_this_screen_set()
    {
        _dir.Add("a", 1, Code("A"));
        _dir.Add("b", 2, Code("B"));
        var a = _desktop.Open("Code.exe", "x - A - Visual Studio Code");
        _desktop.Open("Code.exe", "x - B - Visual Studio Code");
        var c = Start();
        c.Focus("a");
        var left = new Placement(0, 0, 960, 1080, false);
        _desktop.MoveTo(a, left);
        c.Focus("b"); // leaving A saves where its windows are
        _desktop.MoveTo(a, new Placement(500, 500, 900, 900, false)); // something moved it meanwhile

        c.Focus("a");
        Assert.Equal(left, _desktop.PlacementNow(a));
        Assert.NotNull(c.LayoutSaved("a"));
    }

    [Fact]
    public void Each_screen_set_keeps_its_own_layout()
    {
        _dir.Add("a", 1, Code("A"));
        var a = _desktop.Open("Code.exe", "x - A - Visual Studio Code");
        var c = Start();
        c.Focus("a");
        var laptop = new Placement(0, 0, 1920, 1080, true);
        _desktop.MoveTo(a, laptop);
        c.Leave();

        // A second screen plugged in: no layout for it yet, the window is left where it is.
        _desktop.ScreenKey = "0,0,1920,1080@96;1920,0,2560,1440@144";
        var docked = new Placement(1920, 0, 4480, 1440, false);
        _desktop.MoveTo(a, docked);
        c.Focus("a");
        Assert.Equal(docked, _desktop.PlacementNow(a));
        c.Leave();

        // Back on the laptop alone: the laptop's layout.
        _desktop.ScreenKey = "0,0,1920,1080@96";
        _desktop.MoveTo(a, new Placement(10, 10, 20, 20, false));
        c.Focus("a");
        Assert.Equal(laptop, _desktop.PlacementNow(a));
    }

    [Fact]
    public void A_closed_space_opens_its_remembered_windows_again_and_places_them()
    {
        _dir.Add("a", 1);
        var unity = _desktop.Open("Unity.exe", "Bird - Main - PC - Unity 6");
        var c = Start();
        c.AddWindow("a", unity);
        c.Focus("a");
        var spot = new Placement(100, 100, 1500, 900, false);
        _desktop.MoveTo(unity, spot);
        c.Leave();
        _desktop.Close(unity);
        c.WindowGone(unity);

        nint reopened = 0;
        _desktop.OnLaunch = cmd => reopened = _desktop.Open(cmd.File, cmd.Arguments + " - Main - PC - Unity 6");
        c.Focus("a");
        Assert.Equal(new LaunchCommand("Unity.exe", "Bird"), Assert.Single(_desktop.Launched));

        c.WindowShown(reopened); // the window Unity opened shows up
        Assert.Equal("a", c.SpaceOf(reopened));
        Assert.Equal(spot, _desktop.PlacementNow(reopened));
    }

    [Fact]
    public void A_space_with_windows_open_does_not_reopen_the_others_by_itself()
    {
        _dir.Add("a", 1, Code("A"));
        var unity = _desktop.Open("Unity.exe", "Bird - Main - PC - Unity 6");
        var code = _desktop.Open("Code.exe", "x - A - Visual Studio Code");
        var c = Start();
        c.AddWindow("a", unity);
        _desktop.Close(unity);
        c.WindowGone(unity);

        c.Focus("a");
        Assert.Empty(_desktop.Launched); // Code is open: Unity was closed on purpose
        Assert.Single(c.Reopenable("a"));
        Assert.Equal(1, c.Reopen("a"));
        Assert.Single(_desktop.Launched);
        Assert.NotEqual(0, code);
    }

    [Fact]
    public void A_member_kept_from_before_learns_how_it_opens_and_opens_again_once_closed()
    {
        // A Spaces without launches put the window in the space and saved it (0.1.0); this one starts with that state.
        _dir.Add("a", 1, Code("A"));
        var code = _desktop.Open("Code.exe", "x - A - Visual Studio Code");
        var w = _desktop.Find(code)!;
        var c = Start(new SpacesLocalState { Members = [new Membership(code, w.Info.ProcessId, "a")] });
        Assert.Equal("a", c.SpaceOf(code));

        _desktop.Close(code);
        c.WindowGone(code);
        Assert.Single(c.Reopenable("a"));
        Assert.Equal(1, c.Reopen("a"));
    }

    [Fact]
    public void A_window_never_seen_open_here_opens_from_its_rule()
    {
        _dir.Add("a", 1, Code("GameStudio (Workspace)"));
        var c = Start();
        Assert.Empty(c.Reopenable("a")); // nothing knows how to open it

        _desktop.RuleLaunches["GameStudio (Workspace)"] = new LaunchCommand("Code.exe", "GameStudio.code-workspace");
        var c2 = Start();
        c2.Focus("a"); // a space with nothing open opens its windows
        Assert.Equal(new LaunchCommand("Code.exe", "GameStudio.code-workspace"), Assert.Single(_desktop.Launched));
    }

    [Fact]
    public void Close_all_closes_the_space_windows_only_after_saving_their_layout()
    {
        _dir.Add("a", 1, Code("A"));
        var a = _desktop.Open("Code.exe", "x - A - Visual Studio Code");
        var other = _desktop.Open("notepad.exe", "todo");
        var c = Start();
        c.Focus("a");
        c.CloseAll("a");
        Assert.Null(_desktop.Find(a));
        Assert.NotNull(_desktop.Find(other));
        Assert.NotNull(c.LayoutSaved("a"));
    }

    [Fact]
    public void An_app_whose_windows_are_all_hidden_is_muted_until_one_shows()
    {
        _dir.Add("a", 1, Code("A"));
        _dir.Add("b", 2, new WindowRule("s", AppKind.Other, "Slack", "x", null));
        _desktop.NotificationApps["Slack.exe"] = "com.squirrel.slack.slack";
        _desktop.NotificationApps["Code.exe"] = "Microsoft.VisualStudioCode";
        _desktop.Open("Code.exe", "x - A - Visual Studio Code");
        var slack = _desktop.Open("Slack.exe", "Slack");
        var c = Start();
        c.AddWindow("b", slack);

        c.Focus("a");
        Assert.Equal(0, _desktop.NotificationSettings["com.squirrel.slack.slack"]);
        Assert.False(_desktop.NotificationSettings.ContainsKey("Microsoft.VisualStudioCode")); // on screen: left alone

        c.Focus("b"); // Slack shows again: back as it was (never set)
        Assert.Null(_desktop.NotificationSettings["com.squirrel.slack.slack"]);
        c.Leave();
        Assert.Null(_desktop.NotificationSettings["Microsoft.VisualStudioCode"]);
    }

    [Fact]
    public void An_app_the_user_turned_off_is_left_off()
    {
        _dir.Add("a", 1, Code("A"));
        _desktop.NotificationApps["msedge.exe"] = "MSEdge";
        _desktop.NotificationSettings["MSEdge"] = 0;
        _desktop.Open("Code.exe", "x - A - Visual Studio Code");
        _desktop.Open("msedge.exe", "YouTube");
        var c = Start();
        c.Focus("a");
        c.Leave();
        Assert.Equal(0, _desktop.NotificationSettings["MSEdge"]);
        Assert.DoesNotContain(_desktop.Log, l => l.StartsWith("notify MSEdge", StringComparison.Ordinal));
    }

    [Fact]
    public void After_a_crash_muted_apps_are_turned_back_on()
    {
        _dir.Add("a", 1, Code("A"));
        _desktop.NotificationApps["msedge.exe"] = "MSEdge";
        _desktop.NotificationSettings["MSEdge"] = 1;
        _desktop.Open("Code.exe", "x - A - Visual Studio Code");
        _desktop.Open("msedge.exe", "YouTube");
        var c = Start();
        c.Focus("a");
        Assert.Equal(0, _desktop.NotificationSettings["MSEdge"]);

        Start(_saved); // Helm died while focused
        Assert.Equal(1, _desktop.NotificationSettings["MSEdge"]);
    }

    [Fact]
    public void Muting_can_be_turned_off()
    {
        _dir.Add("a", 1, Code("A"));
        _desktop.NotificationApps["msedge.exe"] = "MSEdge";
        _desktop.Open("Code.exe", "x - A - Visual Studio Code");
        _desktop.Open("msedge.exe", "YouTube");
        var c = Start();
        c.Focus("a");
        c.MuteHidden = false;
        Assert.Null(_desktop.NotificationSettings["MSEdge"]);
        Assert.Empty(c.MutedApps);
    }

    [Fact]
    public void A_flash_counts_one_until_the_window_is_seen_and_a_title_gives_its_number()
    {
        _dir.Add("a", 1, Code("A"));
        _dir.Add("b", 2, new WindowRule("s", AppKind.Other, "Slack", "x", null));
        _desktop.Open("Code.exe", "x - A - Visual Studio Code");
        var slack = _desktop.Open("Slack.exe", "Slack");
        var mail = _desktop.Open("msedge.exe", "(3) Inbox - Gmail");
        var c = Start();
        c.AddWindow("b", slack);
        c.AddWindow("b", mail);
        c.Focus("a");

        c.WindowFlashed(slack);
        c.WindowFlashed(slack); // flashing again is still one thing
        var news = c.WindowsOf("b").ToDictionary(w => w.Handle);
        Assert.Equal((1, NotificationSource.Flash), (news[slack].News, news[slack].Source));
        Assert.Equal((3, NotificationSource.Title), (news[mail].News, news[mail].Source));

        _desktop.Rename(slack, "Activity - Team - 12 new items - Slack");
        c.WindowRenamed(slack);
        Assert.Equal(12, c.WindowsOf("b").Single(w => w.Handle == slack).News);

        _desktop.Rename(slack, "Slack");
        c.WindowRenamed(slack);
        c.WindowActivated(slack); // seen (this also switches to its space)
        Assert.Equal(0, c.WindowsOf("b").Single(w => w.Handle == slack).News);
    }

    [Theory]
    [InlineData("(3) Inbox - Gmail", 3)]
    [InlineData("[12] Zalo", 12)]
    [InlineData("Activity - iKame Global - 199 new items - Slack", 199)]
    [InlineData("Messenger - 5 tin nhắn mới", 5)]
    [InlineData("Release v0.112.0 - GitHub", 0)]
    [InlineData("Unity 6000.0 - Bird", 0)]
    public void A_title_s_number(string title, int count) => Assert.Equal(count, WindowNews.CountIn(title));

    [Fact]
    public void Claude_s_question_goes_on_the_vs_code_window_of_its_folder_and_finishing_clears_when_seen()
    {
        _dir.Add("a", 1);
        _dir.Add("b", 2);
        var qdc = _desktop.Open("Code.exe", "x - QDC_Android (Workspace) - Visual Studio Code");
        var helm = _desktop.Open("Code.exe", "y - Helm - Visual Studio Code");
        var c = Start();
        c.AddWindow("a", qdc); // remembered: opens with C:\Desktop\QDC_Android.code-workspace
        c.AddWindow("b", helm);
        _desktop.Folders["QDC_Android (Workspace)"] = [@"C:\Project\QDC\QDC_Android", @"C:\Project\QDC\Shared"];

        c.ClaudeEvent(@"C:\Project\QDC\Shared\Tools", "Claude đang hỏi: Chạy build?");
        var w = c.WindowsOf("a").Single();
        Assert.Equal((1, NotificationSource.Claude, "Claude đang hỏi: Chạy build?"), (w.News, w.Source, w.Note));

        c.ClaudeEvent(@"C:\Project\Helm", WindowNews.DonePrefix + ": Demo chạy rồi");
        Assert.Equal(1, c.WindowsOf("b").Single().News); // by folder name (no workspace file)

        c.WindowActivated(helm); // seen: "done" clears
        Assert.Equal(0, c.WindowsOf("b").Single().News);
        c.WindowActivated(qdc); // a question stays until Claude moves on
        Assert.Equal(1, c.WindowsOf("a").Single().News);
        c.ClaudeEvent(@"C:\Project\QDC\QDC_Android", null);
        Assert.Equal(0, c.WindowsOf("a").Single().News);
    }

    [Fact]
    public void A_browser_window_in_a_space_keeps_its_tabs_and_opens_again_with_them()
    {
        _dir.Add("a", 1, Code("A"));
        _desktop.Open("Code.exe", "x - A - Visual Studio Code");
        var edge = _desktop.Open("msedge.exe", "Pull requests - Profile 1 - Microsoft Edge");
        var c = Start();
        c.AddWindow("a", edge);
        var rule = _dir.List[0].Windows.Single(r => r.Kind == AppKind.Browser);

        c.BrowserReport([
            new BrowserWindow("YouTube", ["https://youtube.com"]),
            new BrowserWindow("Pull requests", ["https://github.com/pulls", "https://zego.ai/issues"]),
        ]);
        Assert.Equal(["https://github.com/pulls", "https://zego.ai/issues"], _dir.Tabs[rule.Id]);

        // Edge closed; the space opens again with nothing open: Code and the saved Edge window come back.
        foreach (var w in _desktop.Windows().ToList())
        {
            _desktop.Close(w.Handle);
            c.WindowGone(w.Handle);
        }
        c.Focus("a");
        Assert.Contains(_desktop.Launched, l => l.Arguments == "--new-window https://github.com/pulls https://zego.ai/issues");
        var reopened = _desktop.Open("msedge.exe", "Pull requests - Microsoft Edge");
        c.WindowShown(reopened);
        Assert.Equal("a", c.SpaceOf(reopened));
        Assert.DoesNotContain(c.Reopenable("a"), r => r.Kind == AppKind.Browser);
    }

    [Fact]
    public void A_window_an_app_of_a_space_opens_joins_that_space_not_the_one_in_front()
    {
        _dir.Add("fairy", 1, Code("fairy"));
        _dir.Add("studio", 2, new WindowRule("s", AppKind.Other, "iKame Studio", "iKame Studio", null));
        _desktop.Open("Code.exe", "x - fairy - Visual Studio Code", pid: 10);
        var studio = _desktop.Open("iKame Studio.exe", "iKame Studio", pid: 20);
        var c = Start();
        c.AddWindow("studio", studio);
        c.Focus("fairy");

        // iKame Studio starts Unity (through a helper process) while Fairy is in front.
        _desktop.Processes[31] = (20, "helper.exe");
        _desktop.Processes[30] = (31, "Unity.exe");
        var unity = _desktop.Open("Unity.exe", "Bird - Main - PC - Unity 6", pid: 30);
        c.WindowShown(unity);
        Assert.Equal("studio", c.SpaceOf(unity));
        Assert.Contains(_dir.List.Single(s => s.Id == "studio").Windows, r => r.Kind == AppKind.Unity && r.Match == "Bird");
    }

    [Fact]
    public void A_window_started_from_the_shell_joins_the_space_in_front()
    {
        _dir.Add("a", 1, Code("A"));
        var folder = _desktop.Open("explorer.exe", "Builds", pid: 5, cls: "CabinetWClass", path: @"C:\Builds");
        _desktop.Open("Code.exe", "x - A - Visual Studio Code", pid: 10);
        var c = Start();
        c.AddWindow("a", folder);
        _desktop.Processes[5] = (4, "explorer.exe");
        c.Focus("a");
        c.Leave();
        _dir.Add("b", 2, Code("B"));
        _desktop.Open("Code.exe", "x - B - Visual Studio Code", pid: 11);
        c.Focus("b");

        // Started from the Start menu: explorer.exe is its parent, but that says nothing about the project.
        _desktop.Processes[40] = (5, "notepad.exe");
        var notes = _desktop.Open("notepad.exe", "todo", pid: 40);
        c.WindowShown(notes);
        Assert.Equal("b", c.SpaceOf(notes));
    }

    [Fact]
    public void Edge_and_coc_coc_on_the_same_page_keep_their_own_tabs()
    {
        _dir.Add("a", 1);
        var edge = _desktop.Open("msedge.exe", "Inbox - Gmail - Microsoft Edge");
        var coccoc = _desktop.Open("browser.exe", "Inbox - Gmail - Cốc Cốc");
        var c = Start();
        c.AddWindow("a", edge);
        c.AddWindow("a", coccoc);
        Assert.Equal("Cốc Cốc", _dir.List[0].Windows.Single(r => r.Kind == AppKind.Browser && r.App != "Edge").App);

        c.BrowserReport([new BrowserWindow("Inbox - Gmail", ["https://mail.google.com", "https://coccoc.com"], "browser.exe")]);
        var cocRule = _dir.List[0].Windows.Single(r => r.App == "Cốc Cốc");
        var edgeRule = _dir.List[0].Windows.Single(r => r.App == "Edge");
        Assert.Equal(2, _dir.Tabs[cocRule.Id].Count);
        Assert.False(_dir.Tabs.ContainsKey(edgeRule.Id));
    }
}
