using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using FluentIcons.Avalonia;
using FluentIcons.Common;
using Helm.Core.Ui;

namespace Helm.Tools.Review;

/// <summary>
/// A short message at the bottom of Review's page or window ("copied"), there for a few seconds. One at a time: a new
/// one replaces the last.
/// </summary>
internal static class ReviewNotice
{
    private static readonly TimeSpan ShownFor = TimeSpan.FromSeconds(4);

    public static void Show(Panel host, string text)
    {
        foreach (var old in host.Children.OfType<Border>().Where(b => b.Tag is NoticeTag).ToList()) host.Children.Remove(old);
        var icon = new SymbolIcon { Symbol = Symbol.ClipboardCheckmark, FontSize = 16, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
        icon.Bind(SymbolIcon.ForegroundProperty, icon.GetResourceObservable("HelmEyebrow"));
        var notice = new Border
        {
            Tag = new NoticeTag(),
            Classes = { "sheet" },
            CornerRadius = new CornerRadius(20),
            Padding = new Thickness(16, 10),
            Margin = new Thickness(24, 0, 24, 24),
            MaxWidth = 560,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Bottom,
            IsHitTestVisible = false,
            Child = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("Auto,*"),
                Children =
                {
                    icon,
                    new TextBlock { [Grid.ColumnProperty] = 1, Text = text, FontSize = 13, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center },
                },
            },
        };
        notice.Bind(Border.BackgroundProperty, notice.GetResourceObservable("HelmSheetBackground"));
        Avalonia.Automation.AutomationProperties.SetLiveSetting(notice, Avalonia.Automation.AutomationLiveSetting.Polite);
        host.Children.Add(notice);
        Motion.Enter(notice);
        DispatcherTimer.RunOnce(() => host.Children.Remove(notice), ShownFor);
    }

    private sealed class NoticeTag;
}
