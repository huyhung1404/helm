using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.LogicalTree;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Styling;

namespace Helm.Tools.NovelReader.Ui.Ink;

/// <summary>
/// Novel Reader's sheets: a page of the pavilion's books. Ink-blue paper by night, rice paper by day, the misty peaks behind
/// the title, a fine gold frame, lantern light and seal red.
/// A sheet is Helm's own card (<see cref="Helm.Core.Ui.Sheet"/>); this gives it the tool's colours, as the theme's keys, so
/// everything in it follows, and lays the picture behind what it holds.
/// </summary>
public static class InkSheet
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
        Tint(card);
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
                    // The gold frame needs a margin of its own: the panel beside the text has none to spare.
                    Child = new Panel { Children = { new InkScene { IsHeader = true, Height = 132, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top }, new InkFrame { IsVisible = pad.Left >= 18 } } },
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

    /// <summary>The tool's colours, as the theme's keys, for everything in <paramref name="part"/>.</summary>
    public static void Tint(Control part)
    {
        part.Resources = Colours();
        // A switch that is on takes the tool's accent, not the page background's colour behind it (BackdropTint, which sets
        // its colours on each switch itself).
        if (part.Styles.Count == 0)
            part.Styles.Add(new Style(x => x.OfType<ToggleSwitch>().Class(":checked").Template().OfType<Border>().Name("SwitchKnobBounds"))
            {
                Setters =
                {
                    new Setter(Border.BackgroundProperty, new DynamicResourceExtension("HelmEyebrow")),
                    new Setter(Border.BorderBrushProperty, new DynamicResourceExtension("HelmEyebrow")),
                },
            });
    }

    /// <summary>The corners inside the card's stroke.</summary>
    private static CornerRadius Inside(CornerRadius c) =>
        new(Math.Max(0, c.TopLeft - 1), Math.Max(0, c.TopRight - 1), Math.Max(0, c.BottomRight - 1), Math.Max(0, c.BottomLeft - 1));

    private static ResourceDictionary Colours()
    {
        var all = new ResourceDictionary();
        all.ThemeDictionaries[ThemeVariant.Dark] = Of("#111A31", "#F0B267", "#33E8C48A", "#B3F0B267", "#B92D22", "#FFFFFF", "#2A1608");
        all.ThemeDictionaries[ThemeVariant.Light] = Of("#FBF5E8", "#9A3412", "#2E7A5A34", "#B39A3412", "#A92A1F", "#FFFFFF", "#FFFFFF");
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

/// <summary>The fine gold line around a sheet, with a fret in each corner, as on an old book's page.</summary>
public sealed class InkFrame : Control
{
    public InkFrame()
    {
        IsHitTestVisible = false;
        ActualThemeVariantChanged += (_, _) => InvalidateVisual();
    }

    public override void Render(DrawingContext g)
    {
        var (w, h) = (Bounds.Width, Bounds.Height);
        if (w < 60 || h < 60) return;
        var light = ActualThemeVariant == ThemeVariant.Light;
        var pen = InkBrush.Line(Color.Parse(light ? "#9A6A34" : "#E8C48A"), 1, light ? 0.45 : 0.38);
        const double inset = 7, bend = 20;
        foreach (var (x, y, sx, sy) in ((double, double, int, int)[])[(inset, inset, 1, 1), (w - inset, inset, -1, 1), (inset, h - inset, 1, -1), (w - inset, h - inset, -1, -1)])
        {
            Point At(double dx, double dy) => new(x + sx * dx, y + sy * dy);
            // The corner steps in twice.
            foreach (var (from, to) in ((Point, Point)[])[(At(bend, 0), At(bend, 7)), (At(bend, 7), At(7, 7)), (At(7, 7), At(7, bend)), (At(7, bend), At(0, bend)),
                (At(bend - 6, 7), At(bend - 6, bend - 6)), (At(bend - 6, bend - 6), At(7, bend - 6))])
                g.DrawLine(pen, from, to);
        }
        g.DrawLine(pen, new Point(inset + bend, inset), new Point(w - inset - bend, inset));
        g.DrawLine(pen, new Point(inset + bend, h - inset), new Point(w - inset - bend, h - inset));
        g.DrawLine(pen, new Point(inset, inset + bend), new Point(inset, h - inset - bend));
        g.DrawLine(pen, new Point(w - inset, inset + bend), new Point(w - inset, h - inset - bend));
    }
}
