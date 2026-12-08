using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Helm.Sdk.Shell;
using Microsoft.Extensions.Logging;

namespace Helm.ToolHost;

/// <summary>
/// Opens a packaged tool's page for a platform's module adapter: starts the tool on first use, records whether the
/// version works (two failed opens in a row set it aside at the next start), and shows a page that says what went
/// wrong, with "Use previous version", instead of failing (a phone's Release build has no readable log).
/// </summary>
public sealed class ToolPages(ToolInstance tool, ToolCatalog catalog, IServiceProvider host, IToolShell shell, string platform, ILogger logger)
{
    private readonly object _gate = new();

    /// <summary>Starts the tool once (its services, data, MCP tools); safe from any thread.</summary>
    public void EnsureStarted()
    {
        lock (_gate) tool.Start(host, shell, platform);
    }

    public Control Open()
    {
        try
        {
            EnsureStarted();
            var page = tool.CreatePage();
            catalog.Store.RecordOpened(tool.Info.Id);
            return page;
        }
        catch (Exception ex)
        {
            var problem = ex.GetBaseException().Message;
            logger.LogError(ex, "Tool {Id} {Version}: the page did not open", tool.Info.Id, tool.Version);
            catalog.Store.RecordFailure(tool.Info.Id, problem);
            return Problem(problem);
        }
    }

    private Control Problem(string problem)
    {
        var text = new StackPanel { Spacing = 12, Margin = new Thickness(24), MaxWidth = 640, HorizontalAlignment = HorizontalAlignment.Left };
        text.Children.Add(new TextBlock { Text = $"{tool.Info.Name} {tool.Version} could not open.", FontSize = 18, FontWeight = Avalonia.Media.FontWeight.SemiBold, TextWrapping = Avalonia.Media.TextWrapping.Wrap });
        text.Children.Add(new SelectableTextBlock { Text = problem, TextWrapping = Avalonia.Media.TextWrapping.Wrap, Opacity = 0.8 });
        if (catalog.Store.PreviousVersion(tool.Info.Id) is { } previous)
        {
            var status = new TextBlock { TextWrapping = Avalonia.Media.TextWrapping.Wrap, Opacity = 0.8 };
            var button = new Button { Content = $"Use version {previous}" };
            button.Click += (_, _) =>
            {
                try
                {
                    catalog.Store.UseVersion(tool.Info.Id, previous);
                    button.IsEnabled = false;
                    status.Text = $"Helm uses {tool.Info.Name} {previous} from its next start.";
                }
                catch (Exception ex)
                {
                    status.Text = ex.Message;
                }
            };
            text.Children.Add(button);
            text.Children.Add(status);
        }
        return new ScrollViewer { Content = text };
    }
}
