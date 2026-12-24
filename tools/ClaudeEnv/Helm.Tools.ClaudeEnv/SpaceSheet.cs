using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.LogicalTree;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Styling;

namespace Helm.Tools.ClaudeEnv;

/// <summary>
/// Env Switch's sheets: a window into the same sky as the map. Stars and a nebula behind what they hold, a planet and a ship
/// passing behind the title.
/// A sheet is Helm's own card (<see cref="Helm.Core.Ui.Sheet"/>); this gives it the tool's colours, as the theme's keys, so
/// everything in it follows, and lays the picture behind what it holds.
/// </summary>
internal static class SpaceSheet
{
    /// <summary>Dresses the sheet opened last over <paramref name="anchor"/>'s page. Call it right after opening one.</summary>
    public static void DressLast(Control anchor)
    {
        if (OverlayLayer.GetOverlayLayer(anchor)?.Children.LastOrDefault() is { } overlay
            && overlay.GetSelfAndLogicalDescendants().OfType<Border>().FirstOrDefault(b => b.Classes.Contains("sheet")) is { } card) Dress(card);
    }

    public static void Dress(Border card)
    {
        if (card.Child is not { } body || body is Panel { Name: "Dressed" }) return;
        card.Resources = Colours();
        // A switch that is on takes the sheet's accent, not the page background's colour behind it (BackdropTint, which sets
        // its colours on each switch itself).
        if (card.Styles.Count == 0)
            card.Styles.Add(new Style(x => x.OfType<ToggleSwitch>().Class(":checked").Template().OfType<Border>().Name("SwitchKnobBounds"))
            {
                Setters =
                {
                    new Setter(Border.BackgroundProperty, new DynamicResourceExtension("HelmEyebrow")),
                    new Setter(Border.BorderBrushProperty, new DynamicResourceExtension("HelmEyebrow")),
                },
            });
        var pad = card.Padding;
        card.Child = null;
        card.Child = new Panel
        {
            Name = "Dressed",
            Children =
            {
                new Border
                {
                    // Out to the card's edge, inside its stroke.
                    Margin = new Thickness(-pad.Left, -pad.Top, -pad.Right, -pad.Bottom),
                    // Followed, not read once: a card just opened gets its corners from the theme a moment later.
                    [!Border.CornerRadiusProperty] = card.GetObservable(Border.CornerRadiusProperty, Inside).ToBinding(),
                    ClipToBounds = true,
                    IsHitTestVisible = false,
                    Child = new SkyView(),
                },
                // The card's stroke, over the picture: under it, the picture thins it at the corners.
                new Border
                {
                    Margin = new Thickness(-pad.Left - 1, -pad.Top - 1, -pad.Right - 1, -pad.Bottom - 1),
                    BorderThickness = new Thickness(1),
                    IsHitTestVisible = false,
                    [!Border.CornerRadiusProperty] = card.GetObservable(Border.CornerRadiusProperty).ToBinding(),
                    [!Border.BorderBrushProperty] = new DynamicResourceExtension("HelmGlassStroke"),
                },
                body,
            },
        };
        card.BorderBrush = Brushes.Transparent;
    }

    /// <summary>The corners inside the card's stroke.</summary>
    private static CornerRadius Inside(CornerRadius c) =>
        new(Math.Max(0, c.TopLeft - 1), Math.Max(0, c.TopRight - 1), Math.Max(0, c.BottomRight - 1), Math.Max(0, c.BottomLeft - 1));

    private static ResourceDictionary Colours()
    {
        var all = new ResourceDictionary();
        all.ThemeDictionaries[ThemeVariant.Dark] = Of("#0C1130", "#A9B8FF", "#33A9B8FF", "#CC8E7BFF", "#6A4BE8", "#FFFFFF", "#12123A");
        all.ThemeDictionaries[ThemeVariant.Light] = Of("#F5F4FF", "#4F3CC9", "#264F3CC9", "#B34F3CC9", "#5B40DB", "#FFFFFF", "#FFFFFF");
        return all;
    }

    private static ResourceDictionary Of(string sheet, string accent, string stroke, string strong, string pill, string pillText, string knob)
    {
        static IBrush Paint(string colour) => new ImmutableSolidColorBrush(Color.Parse(colour));
        var keys = new ResourceDictionary
        {
            ["HelmSheetBackground"] = Paint(sheet),
            ["HelmEyebrow"] = Paint(accent),
            ["HelmGlassStroke"] = Paint(stroke),
            ["HelmGlassStrokeStrong"] = Paint(strong),
            ["HelmPillBackground"] = Paint(pill),
            ["HelmPillForeground"] = Paint(pillText),
        };
        foreach (var state in (string[])["", "PointerOver", "Pressed"])
        {
            keys["ToggleSwitchKnobFillOn" + state] = Paint(knob);
            keys["CheckBoxCheckBackgroundFillChecked" + state] = keys["CheckBoxCheckBackgroundStrokeChecked" + state] = Paint(accent);
            keys["CheckBoxCheckGlyphForegroundChecked" + state] = Paint(knob);
            keys["SliderTrackValueFill" + state] = keys["SliderThumbBackground" + state] = Paint(accent);
        }
        return keys;
    }
}
