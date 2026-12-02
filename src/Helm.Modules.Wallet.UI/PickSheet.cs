using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using FluentIcons.Avalonia;

namespace Helm.Modules.Wallet.Ui;

/// <summary>
/// A short list to pick from, in a sheet: who money that came in pays back (a split session), or which credit a payment
/// pays. Each choice is a row (a picture when it has one, a title, a line under it); a tap picks it.
/// </summary>
public sealed class PickSheet : UserControl
{
    public sealed record Choice(string Title, string Detail, AccountFace? Face, bool Highlight, Action Pick);

    public PickSheet(string eyebrow, string title, string hint, IReadOnlyList<Choice> choices, Action close)
    {
        Styles.Add(new Avalonia.Markup.Xaml.Styling.StyleInclude(new Uri("avares://Helm.Modules.Wallet.UI/"))
        {
            Source = new Uri("avares://Helm.Modules.Wallet.UI/WalletStyles.axaml"),
        });
        var list = new StackPanel { Spacing = 8 };
        var header = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var titles = new StackPanel { Spacing = 2 };
        titles.Children.Add(new TextBlock { Text = eyebrow, Classes = { "eyebrow" } });
        titles.Children.Add(new TextBlock { Text = title, FontSize = 20, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap });
        if (hint.Length > 0) titles.Children.Add(new TextBlock { Text = hint, Classes = { "muted" }, FontSize = 13, TextWrapping = TextWrapping.Wrap });
        header.Children.Add(titles);
        var closeButton = new Button
        {
            Classes = { "chip" },
            VerticalAlignment = VerticalAlignment.Top,
            Content = new SymbolIcon { Symbol = FluentIcons.Common.Symbol.Dismiss, FontSize = 14 },
        };
        Avalonia.Automation.AutomationProperties.SetName(closeButton, "Đóng");
        closeButton.Click += (_, _) => close();
        Grid.SetColumn(closeButton, 1);
        header.Children.Add(closeButton);
        list.Children.Add(header);
        foreach (var choice in choices)
        {
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 12 };
            if (choice.Face is { } face) row.Children.Add(new AccountAvatar { Face = face, Width = 36, Height = 36, CornerRadius = 11, VerticalAlignment = VerticalAlignment.Center });
            var text = new StackPanel { Spacing = 1, VerticalAlignment = VerticalAlignment.Center };
            text.Children.Add(new TextBlock { Text = choice.Title, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap });
            if (choice.Detail.Length > 0) text.Children.Add(new TextBlock { Text = choice.Detail, Classes = { "muted" }, FontSize = 12, TextWrapping = TextWrapping.Wrap });
            Grid.SetColumn(text, 1);
            row.Children.Add(text);
            var chevron = new SymbolIcon { Symbol = FluentIcons.Common.Symbol.ChevronRight, FontSize = 14, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(chevron, 2);
            row.Children.Add(chevron);
            var button = new Button
            {
                Classes = { "glass", "lift" },
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Padding = new Thickness(16, 12),
                Content = row,
            };
            if (choice.Highlight) button.Classes.Add("next");
            Avalonia.Automation.AutomationProperties.SetName(button, choice.Title);
            button.Click += (_, _) => choice.Pick();
            list.Children.Add(button);
        }
        if (choices.Count == 0) list.Children.Add(new TextBlock { Text = "Không có gì để chọn.", Classes = { "muted" } });
        Content = list;
    }
}
