namespace Helm.Tools.Spaces;

/// <summary>
/// How a window is found again after a restart: VS Code by its folder, Unity by its project, Explorer by its path.
/// Other windows are only kept while they are open (by handle).
/// </summary>
public static class WindowRules
{
    public static AppKind KindOf(string exe) => exe.ToLowerInvariant() switch
    {
        "code.exe" or "cursor.exe" or "code - insiders.exe" => AppKind.VsCode,
        "unity.exe" => AppKind.Unity,
        "explorer.exe" => AppKind.Explorer,
        "msedge.exe" or "chrome.exe" or "firefox.exe" or "brave.exe" or "browser.exe" /* Cốc Cốc */ => AppKind.Browser,
        "windowsterminal.exe" or "wt.exe" or "cmd.exe" or "powershell.exe" or "pwsh.exe" => AppKind.Terminal,
        "slack.exe" or "teams.exe" or "ms-teams.exe" or "zalo.exe" or "telegram.exe" or "discord.exe" => AppKind.Chat,
        _ => AppKind.Other,
    };

    /// <summary>The app's name as people say it ("VS Code"), from its exe.</summary>
    public static string AppName(string exe)
    {
        var name = Path.GetFileNameWithoutExtension(exe);
        return KindOf(exe) switch
        {
            AppKind.VsCode => name.Equals("cursor", StringComparison.OrdinalIgnoreCase) ? "Cursor" : "VS Code",
            AppKind.Unity => "Unity",
            AppKind.Explorer => "Explorer",
            AppKind.Terminal => "Terminal",
            AppKind.Browser when exe.Equals("browser.exe", StringComparison.OrdinalIgnoreCase) => "Cốc Cốc",
            AppKind.Browser when exe.Equals("msedge.exe", StringComparison.OrdinalIgnoreCase) => "Edge",
            AppKind.Browser when exe.Equals("chrome.exe", StringComparison.OrdinalIgnoreCase) => "Chrome",
            _ => name.Length > 0 ? char.ToUpperInvariant(name[0]) + name[1..] : exe,
        };
    }

    /// <summary>The part of the title that names the project ("QDC_Android (Workspace)"), or null.</summary>
    public static string? KeyOf(WindowInfo w)
    {
        switch (KindOf(w.Exe))
        {
            case AppKind.VsCode:
            {
                // "<file> - <folder> - Visual Studio Code": the part before the app's name.
                var parts = w.Title.Split(" - ");
                return parts.Length >= 2 ? parts[^2].Trim() : null;
            }
            case AppKind.Unity:
            {
                // "<project> - <scene> - <platform> - Unity 6…"
                var i = w.Title.IndexOf(" - ", StringComparison.Ordinal);
                return i > 0 && w.Title.Contains("Unity", StringComparison.Ordinal) ? w.Title[..i].Trim() : null;
            }
            case AppKind.Explorer:
                return w.Class == "CabinetWClass" ? w.ExplorerPath : null;
            default:
                return null;
        }
    }

    /// <summary>A rule that finds this window again after a restart (null: it can only be kept while open).</summary>
    public static WindowRule? RuleFor(WindowInfo w, string id)
    {
        var key = KeyOf(w);
        if (key is null) return null;
        var kind = KindOf(w.Exe);
        var launch = kind switch
        {
            AppKind.Explorer => $"explorer \"{key}\"",
            _ => null,
        };
        return new WindowRule(id, kind, AppName(w.Exe), key, launch);
    }

    /// <summary>Whether the window is the one the rule names.</summary>
    public static bool Matches(WindowRule rule, WindowInfo w) =>
        rule.Kind != AppKind.Other && rule.Kind != AppKind.Browser
        && KindOf(w.Exe) == rule.Kind
        && string.Equals(KeyOf(w), rule.Match, StringComparison.OrdinalIgnoreCase);
}
