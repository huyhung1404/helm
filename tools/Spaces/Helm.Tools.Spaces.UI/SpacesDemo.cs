namespace Helm.Tools.Spaces;

public enum SpacesDemoStage
{
    /// <summary>QDC Android focused, Helm and GameStudio running hidden with news, Fairy closed.</summary>
    Focused,

    /// <summary>The same spaces, none focused: plain Windows.</summary>
    Normal,

    /// <summary>No space yet.</summary>
    FirstRun,
}

/// <summary>Made-up spaces, windows and layouts for the Gallery (no Win32).</summary>
public static class SpacesDemo
{
    private static readonly DateTimeOffset Now = new(2026, 12, 14, 10, 40, 0, TimeSpan.FromHours(7));

    private static ScreenLayout[] Layouts(bool current = true) =>
    [
        new("PC công ty", "2 màn hình (2560×1440 + 1920×1080)", Now.AddMinutes(-12), IsThisPc: true, IsCurrent: current),
        new("PC công ty", "chỉ màn hình chính (2560×1440)", Now.AddDays(-3), IsThisPc: true, IsCurrent: false),
        new("PC nhà", "1 màn hình (3440×1440)", Now.AddDays(-1).AddHours(-14), IsThisPc: false, IsCurrent: false),
    ];

    public static IReadOnlyList<SpaceCard> Spaces(SpacesDemoStage stage)
    {
        if (stage == SpacesDemoStage.FirstRun) return [];
        var focused = stage == SpacesDemoStage.Focused;

        var qdc = new Space("qdc", "QDC Android", "#22D3EE", 1,
        [
            new("q1", AppKind.VsCode, "VS Code", "QDC_Android", @"code C:\Project\QDC\QDC_Android.code-workspace"),
            new("q2", AppKind.Unity, "Unity", "QDC_Android", @"Unity -projectPath C:\Project\QDC\QDC_Android"),
            new("q3", AppKind.Terminal, "Terminal", @"QDC_Android\Library\MCPForUnity", @"wt -d C:\Project\QDC\QDC_Android"),
            new("q4", AppKind.Browser, "Edge", "QDC", "msedge --new-window (6 tab đã lưu)"),
            new("q5", AppKind.Explorer, "Explorer", @"C:\Project\QDC\Builds", @"explorer C:\Project\QDC\Builds"),
        ], Icon: "Phone");
        var helm = new Space("helm", "Helm", "#A78BFA", 2,
        [
            new("h1", AppKind.VsCode, "VS Code", "Helm", @"code C:\Project\Helm"),
            new("h2", AppKind.Browser, "Edge", "Helm", "msedge --new-window (3 tab đã lưu)"),
            new("h3", AppKind.Terminal, "Terminal", "Helm", @"wt -d C:\Project\Helm"),
        ], Icon: "Rocket");
        var studio = new Space("studio", "GameStudio", "#F59E0B", 3,
        [
            new("g1", AppKind.VsCode, "VS Code", "GameStudio", @"code C:\Project\GameStudio"),
            new("g2", AppKind.Other, "iKame Studio", "iKame Studio", null),
            new("g3", AppKind.Browser, "Edge", "GameStudio", "msedge --new-window (4 tab đã lưu)"),
        ], Icon: "Games");
        var fairy = new Space("fairy", "Fairy", "#F97316", 4,
        [
            new("f1", AppKind.VsCode, "VS Code", "fairy", @"code C:\Project\fairy"),
            new("f2", AppKind.Terminal, "Terminal", "ssh fairy", "wt ssh fairy"),
        ], Icon: "Sparkle");

        return
        [
            new(qdc, focused ? SpaceState.Focused : SpaceState.Running,
            [
                new(qdc.Windows[0], "MCP với Zego platform - QDC_Android (Workspace) - Visual Studio Code", 1, NotificationSource.Claude, "Claude đang hỏi: “Chạy build Android?”"),
                new(qdc.Windows[1], "QDC_Android - Initialization - Windows, Mac, Linux - Unity 6"),
                new(qdc.Windows[2], @"MCP Server - C:\Project\QDC\QDC_Android\Library\MCPForUnity"),
                new(qdc.Windows[3], "4.0 Feedback - Hotpot Loop - Google Trang tính"),
                new(qdc.Windows[4], null),
            ], null, Layouts(), Now.AddMinutes(-90), Now),
            new(helm, SpaceState.Running,
            [
                new(helm.Windows[0], "Spaces demo - Helm (Workspace) - Visual Studio Code", 1, NotificationSource.Claude, "Claude đã xong: “Demo Gallery đã chạy”"),
                new(helm.Windows[1], "Actions · Release v0.112.0", 1, NotificationSource.Flash),
                new(helm.Windows[2], "pwsh - Helm"),
            ], null, Layouts(), Now.AddMinutes(-25), Now),
            new(studio, SpaceState.Running,
            [
                new(studio.Windows[0], "Kịch bản test Bird Cube - GameStudio (Workspace) - Visual Studio Code"),
                new(studio.Windows[1], "iKame Studio", 3, NotificationSource.Title),
                new(studio.Windows[2], "Zego · Bird Cube · Issues", 1, NotificationSource.Flash),
            ], null, Layouts(current: false), Now.AddHours(-3), Now),
            new(fairy, SpaceState.Closed,
            [
                new(fairy.Windows[0], null),
                new(fairy.Windows[1], null),
            ], null, Layouts(), Now.AddDays(-1).AddHours(-2), Now),
        ];
    }

    public static IReadOnlyList<SharedApp> Shared() =>
    [
        new(AppKind.Chat, "Slack", "Slack.exe"),
        new(AppKind.Other, "Spotify", "Spotify.exe"),
    ];

    public static IReadOnlyList<LooseWindow> Loose() =>
    [
        new(AppKind.Browser, "Edge", "YouTube - lofi hip hop radio", 501, "msedge.exe"),
        new(AppKind.Other, "Notepad", "ghi chú họp 14-12.txt", 502, "notepad.exe"),
    ];

    public static SpacesViewModel Page(SpacesDemoStage stage) => new(new DemoSpacesBackend(stage));

    public static SpacesOverlayModel Overlay(OverlayMode mode)
    {
        var backend = new DemoSpacesBackend(SpacesDemoStage.Focused);
        IReadOnlyList<SpaceCard> cards = [backend.WindowsCard(), .. backend.Cards()];
        return mode switch
        {
            OverlayMode.Dropping => new(cards, mode, pulled: "helm", dragged: "Edge · GitHub Pull requests"),
            OverlayMode.Hover => new(cards, mode, pulled: "helm"),
            _ => new(cards, mode),
        };
    }

    /// <summary>The editor sheet over QDC Android, with the windows that could be added.</summary>
    public static SpaceEditorModel Editor()
    {
        var backend = new DemoSpacesBackend(SpacesDemoStage.Focused);
        return new(backend, backend.Cards()[0]);
    }
}
