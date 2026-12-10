using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace Helm.Tools.Review;

/// <summary>
/// Draws a report's Markdown blocks as Avalonia controls: selectable text (Hùng copies from reports), pictures inline at
/// reading width (a tap opens the viewer), code in a mono card.
/// </summary>
public static class MarkdownView
{
    private static readonly FontFamily Mono = new("Cascadia Mono, Consolas, monospace");

    /// <param name="picture">A picture of the item by its file name (null: not in the item).</param>
    /// <param name="open">What tapping a picture does (null: nothing).</param>
    /// <param name="size">The body text size (Cài đặt → Cỡ chữ); headings and code follow it.</param>
    /// <param name="missing">What a picture not there yet says ({0}: its file); default: it is not in the item.</param>
    public static Control Build(IReadOnlyList<MdBlock> blocks, double size, Func<string, Bitmap?> picture, Func<string, Action?> open,
        string? missing = null)
    {
        Missing = missing ?? "Không có ảnh {0} trong bản này";
        var panel = new StackPanel { Spacing = 10 };
        MdBlock? previous = null;
        foreach (var block in blocks)
        {
            var control = Block(block, size, picture, open);
            // A heading after other text gets air above it.
            if (block is MdHeading && previous is not null) control.Margin = new Thickness(0, 10, 0, 0);
            panel.Children.Add(control);
            previous = block;
        }
        return panel;
    }

    [ThreadStatic] private static string? Missing;

    private static Control Block(MdBlock block, double size, Func<string, Bitmap?> picture, Func<string, Action?> open) => block switch
    {
        MdHeading h => Text(h.Spans, size * h.Level switch { 1 => 1.5, 2 => 1.3, 3 => 1.12, _ => 1.04 }, FontWeight.SemiBold),
        MdParagraph p => Text(p.Spans, size),
        MdList list => List(list, size),
        MdCode code => new Border
        {
            Classes = { "badge" },
            Padding = new Thickness(12, 10),
            CornerRadius = new CornerRadius(8),
            Child = new SelectableTextBlock { Text = code.Text, FontFamily = Mono, FontSize = size - 2, TextWrapping = TextWrapping.Wrap },
        },
        MdQuote q => Themed(new Border
        {
            BorderThickness = new Thickness(3, 0, 0, 0),
            Padding = new Thickness(12, 2, 0, 2),
            Child = Text(q.Spans, size, secondary: true),
        }, Border.BorderBrushProperty, "HelmEyebrow"),
        MdPicture p => Picture(p, picture(p.File), open(p.File)),
        MdRule => Themed(new Border { Height = 1, Margin = new Thickness(0, 6) }, Border.BackgroundProperty, "HelmGlassStroke"),
        _ => new Panel(),
    };

    /// <summary>A theme colour that follows light/dark.</summary>
    private static T Themed<T>(T control, AvaloniaProperty property, string key) where T : Control
    {
        control.Bind(property, control.GetResourceObservable(key));
        return control;
    }

    private static SelectableTextBlock Text(IReadOnlyList<MdSpan> spans, double size, FontWeight? weight = null, bool secondary = false)
    {
        var text = new SelectableTextBlock { FontSize = size, TextWrapping = TextWrapping.Wrap, LineHeight = size * 1.5 };
        if (weight is { } w) text.FontWeight = w;
        if (secondary) text.Classes.Add("secondary");
        var inlines = new InlineCollection();
        foreach (var span in spans)
        {
            var run = new Run(span.Text);
            switch (span.Style)
            {
                case MdStyle.Bold:
                    run.FontWeight = FontWeight.SemiBold;
                    break;
                case MdStyle.Italic:
                    run.FontStyle = FontStyle.Italic;
                    break;
                case MdStyle.Code:
                    run.FontFamily = Mono;
                    run.FontSize = size - 1.5;
                    run.Bind(TextElement.ForegroundProperty, text.GetResourceObservable("HelmEyebrow"));
                    break;
            }
            inlines.Add(run);
        }
        text.Inlines = inlines;
        return text;
    }

    private static Control List(MdList list, double size)
    {
        var panel = new StackPanel { Spacing = 6 };
        for (var i = 0; i < list.Items.Count; i++)
        {
            var mark = new TextBlock
            {
                Text = list.Ordered ? $"{list.Start + i}." : "•",
                FontSize = size,
                MinWidth = list.Ordered ? 22 : 14,
                Margin = new Thickness(4, 0, 6, 0),
                Classes = { "secondary" },
            };
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
            var text = Text(list.Items[i], size);
            Grid.SetColumn(text, 1);
            row.Children.Add(mark);
            row.Children.Add(text);
            panel.Children.Add(row);
        }
        return panel;
    }

    private static Control Picture(MdPicture md, Bitmap? bitmap, Action? open)
    {
        var caption = new TextBlock
        {
            Text = string.IsNullOrWhiteSpace(md.Alt) ? md.File : $"{md.Alt} · {md.File}",
            Classes = { "muted" },
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap,
        };
        Control frame = bitmap is null
            ? new Border
            {
                Classes = { "badge" },
                Padding = new Thickness(12, 10),
                Child = new TextBlock { Text = string.Format(Missing ?? "Không có ảnh {0} trong bản này", md.File), Classes = { "muted" } },
            }
            : new Border
            {
                CornerRadius = new CornerRadius(10),
                ClipToBounds = true,
                HorizontalAlignment = HorizontalAlignment.Left,
                Child = new Image { Source = bitmap, Stretch = Stretch.Uniform, MaxHeight = 420, StretchDirection = StretchDirection.DownOnly },
            };
        var stack = new StackPanel { Spacing = 6, Children = { frame, caption } };
        if (open is null || bitmap is null) return stack;
        var button = new Button
        {
            Classes = { "rowhit" },
            Padding = new Thickness(0),
            HorizontalAlignment = HorizontalAlignment.Left,
            Content = stack,
            Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand),
        };
        ToolTip.SetTip(button, "Xem lớn");
        Avalonia.Automation.AutomationProperties.SetName(button, md.Alt.Length > 0 ? md.Alt : md.File);
        button.Click += (_, _) => open();
        return button;
    }
}
