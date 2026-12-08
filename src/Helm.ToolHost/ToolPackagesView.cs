using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Automation;
using Avalonia.Media;

namespace Helm.ToolHost;

/// <summary>
/// General → Tools, below the switches: the tool packages on this device. Each shows its version, what went wrong
/// (a version set aside, a package that did not load), and "Use version x" for the one before it. A change of version
/// takes effect at Helm's next start. Built from Helm's theme classes (glass, head, muted, chip), so it looks like the
/// rest of General on every platform.
/// </summary>
public sealed class ToolPackagesView : UserControl
{
    private readonly ToolCatalog _catalog;
    private readonly StackPanel _rows = new() { Spacing = 8 };

    private ToolPackagesView(ToolCatalog catalog)
    {
        _catalog = catalog;
        var header = new StackPanel { Spacing = 2 };
        header.Children.Add(new TextBlock { Classes = { "head" }, Text = "Tool packages" });
        header.Children.Add(new TextBlock
        {
            Classes = { "secondary" },
            TextWrapping = TextWrapping.Wrap,
            Text = "These tools update on their own, without a Helm update. A version that fails to open twice in a row is set aside for the one before it.",
        });
        var card = new Border { Classes = { "glass" }, Child = new StackPanel { Spacing = 12, Children = { header, _rows } } };
        Content = card;
        Fill();
    }

    /// <summary>The view, or null when this device has no tool package.</summary>
    public static ToolPackagesView? Create(ToolCatalog catalog) => catalog.Entries().Count == 0 ? null : new ToolPackagesView(catalog);

    private void Fill()
    {
        _rows.Children.Clear();
        foreach (var entry in _catalog.Entries().OrderBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase))
            _rows.Children.Add(Row(entry));
    }

    private Control Row(ToolCatalogEntry entry)
    {
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(new TextBlock { Text = entry.Name, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
        var state = entry.Version is null ? "No usable version" : entry.Loaded ? $"Version {entry.Version}" : $"Version {entry.Version} · not loaded";
        text.Children.Add(new TextBlock { Classes = { "muted" }, FontSize = 12, Text = state });
        if (entry.Problem is { } problem)
            text.Children.Add(new SelectableTextBlock { Classes = { "muted" }, FontSize = 12, TextWrapping = TextWrapping.Wrap, Foreground = Brushes.IndianRed, Text = problem });
        var status = new TextBlock { Classes = { "muted" }, FontSize = 12, TextWrapping = TextWrapping.Wrap, IsVisible = false };
        text.Children.Add(status);

        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 12 };
        row.Children.Add(text);
        if (entry.PreviousVersion is { } previous)
        {
            var button = new Button { Classes = { "chip" }, Content = $"Use {previous}", VerticalAlignment = VerticalAlignment.Center };
            AutomationProperties.SetName(button, $"Use {entry.Name} {previous}");
            button.Click += (_, _) =>
            {
                try
                {
                    _catalog.Store.UseVersion(entry.Id, previous);
                    status.Text = $"Helm uses {previous} from its next start.";
                    button.IsEnabled = false;
                }
                catch (Exception ex)
                {
                    status.Text = ex.Message;
                }
                status.IsVisible = true;
            };
            Grid.SetColumn(button, 1);
            row.Children.Add(button);
        }
        return new Border { Padding = new Thickness(0, 4), Child = row };
    }
}
