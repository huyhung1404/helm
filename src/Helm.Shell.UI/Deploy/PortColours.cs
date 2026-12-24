using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Styling;

namespace Helm.Deploy.Ui;

/// <summary>
/// The port's colours, as the theme's keys (deep water and signal orange by night, sea mist by day): the Deploy tool's
/// look on the pages the core draws itself. The tool keeps its own copy: a package cannot reach the shell.
/// </summary>
internal static class PortColours
{
    private static readonly string[] Others = ["#22D3EE", "#A78BFA", "#F59E0B", "#F97316", "#34D399", "#F472B6", "#A3E635"];

    /// <summary>An item's colour, the same as on the Deploy page, for a promotion ("keyboard:stable") too.</summary>
    public static Color Of(string key) => Color.Parse(key.Split(':')[0] switch
    {
        "helm" => "#4DA3FF",
        "flow" => "#22D3EE",
        "review" => "#A78BFA",
        "keyboard" => "#F59E0B",
        "deploy" => "#F97316",
        "spaces" => "#34D399",
        "claude-env" => "#F472B6",
        "novel" => "#A3E635",
        var id => Others[(int)(id.Aggregate(2166136261u, (h, c) => unchecked((h ^ c) * 16777619u)) % (uint)Others.Length)],
    });

    /// <summary>Everything in <paramref name="part"/> takes the port's colours.</summary>
    public static void Tint(Control part)
    {
        var all = new ResourceDictionary();
        all.ThemeDictionaries[ThemeVariant.Dark] = Keys("#0B1F38", "#FFB45E", "#3D7CC4D6", "#B3FFB45E", "#1A7CC4D6", "#2E7CC4D6", "#BFD6E2", "#2A1608");
        all.ThemeDictionaries[ThemeVariant.Light] = Keys("#F0F8FA", "#A8480C", "#40127080", "#B3A8480C", "#B3FFFFFF", "#FFFFFF", "#43606C", "#FFFFFF");
        part.Resources = all;
    }

    private static ResourceDictionary Keys(string sheet, string accent, string stroke, string strong, string glass, string hover, string second, string glyph)
    {
        static IBrush Paint(string colour) => new ImmutableSolidColorBrush(Color.Parse(colour));
        var keys = new ResourceDictionary
        {
            ["HelmSheetBackground"] = Paint(sheet),
            ["HelmEyebrow"] = Paint(accent),
            ["HelmGlassStroke"] = Paint(stroke),
            ["HelmGlassStrokeStrong"] = Paint(strong),
            ["HelmGlass"] = Paint(glass),
            ["HelmGlassHover"] = Paint(hover),
            ["HelmSecondaryText"] = Paint(second),
        };
        foreach (var state in (string[])["", "PointerOver", "Pressed"])
        {
            keys["CheckBoxCheckBackgroundFillChecked" + state] = keys["CheckBoxCheckBackgroundStrokeChecked" + state] = Paint(accent);
            keys["CheckBoxCheckGlyphForegroundChecked" + state] = Paint(glyph);
        }
        return keys;
    }
}
