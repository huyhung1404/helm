using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using FluentIcons.Avalonia;

namespace Helm.Modules.Wallet.Ui;

/// <summary>
/// The mandatory card's sheet: next month's must-pays one by one with the total, then what this month still has (paid
/// ones ticked). Bills, instalments and card bills each in the month they are due.
/// </summary>
public sealed class MandatorySheet : UserControl
{
    public MandatorySheet(MandatoryCard card, Action close)
    {
        Styles.Add(new Avalonia.Markup.Xaml.Styling.StyleInclude(new Uri("avares://Helm.Modules.Wallet.UI/"))
        {
            Source = new Uri("avares://Helm.Modules.Wallet.UI/WalletStyles.axaml"),
        });
        var list = new StackPanel { Spacing = 14 };
        var header = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var titles = new StackPanel { Spacing = 2 };
        titles.Children.Add(new TextBlock { Text = "CHI BẮT BUỘC", Classes = { "eyebrow" } });
        titles.Children.Add(new TextBlock { Text = $"{card.NextTitle}: {card.NextTotalText}", FontSize = 20, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap });
        titles.Children.Add(new TextBlock
        {
            Text = "Tiền nhà và các hoá đơn hằng tháng, kỳ trả góp, hoá đơn thẻ và trả sau: những khoản phải trả trước khi tiêu gì khác.",
            Classes = { "muted" }, FontSize = 13, TextWrapping = TextWrapping.Wrap,
        });
        header.Children.Add(titles);
        var closeButton = new Button
        {
            Classes = { "chip" }, VerticalAlignment = VerticalAlignment.Top,
            Content = new SymbolIcon { Symbol = FluentIcons.Common.Symbol.Dismiss, FontSize = 14 },
        };
        Avalonia.Automation.AutomationProperties.SetName(closeButton, "Đóng");
        closeButton.Click += (_, _) => close();
        Grid.SetColumn(closeButton, 1);
        header.Children.Add(closeButton);
        list.Children.Add(header);

        list.Children.Add(Section(card.NextTitle, card.NextLines));
        if (card.UnknownText.Length > 0) list.Children.Add(new TextBlock { Text = card.UnknownText, Classes = { "muted" }, FontSize = 12 });
        list.Children.Add(Section("Tháng này · " + card.ThisMonthText.Replace("Tháng này ", ""), card.ThisLines));
        Content = list;
    }

    private static Control Section(string title, IEnumerable<MandatoryLine> lines)
    {
        var panel = new StackPanel { Spacing = 4 };
        panel.Children.Add(new TextBlock { Text = title, Classes = { "field" } });
        var any = false;
        foreach (var line in lines)
        {
            any = true;
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,Auto,*,Auto"), ColumnSpacing = 10 };
            var tick = new SymbolIcon
            {
                Symbol = FluentIcons.Common.Symbol.CheckmarkCircle, IconVariant = FluentIcons.Common.IconVariant.Filled, FontSize = 16,
                IsVisible = line.Paid, VerticalAlignment = VerticalAlignment.Center, Width = 16,
            };
            tick.Bind(SymbolIcon.ForegroundProperty, tick.GetResourceObservable("HelmSuccess"));
            row.Children.Add(tick);
            var due = new TextBlock { Text = line.DueText, Classes = { "muted" }, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Width = 40 };
            Grid.SetColumn(due, 1);
            row.Children.Add(due);
            var name = new TextBlock { Text = line.Title, FontSize = 13, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(name, 2);
            row.Children.Add(name);
            var amount = new TextBlock { Text = line.AmountText, FontSize = 13, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(amount, 3);
            row.Children.Add(amount);
            panel.Children.Add(new Border { Classes = { "glass" }, Padding = new Thickness(12, 8), Opacity = line.Paid ? 0.55 : 1, Child = row });
        }
        if (!any) panel.Children.Add(new TextBlock { Text = "Không có khoản nào.", Classes = { "muted" } });
        return panel;
    }
}
