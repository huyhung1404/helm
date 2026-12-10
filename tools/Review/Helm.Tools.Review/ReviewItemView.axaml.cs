using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using FluentIcons.Avalonia;
using FluentIcons.Common;
using Helm.Core.Ui;

namespace Helm.Tools.Review;

/// <summary>
/// One item: its header (Lưu, ⧉ / back to the tab, folder, Đóng), its tabs (report, pictures, each page or text file)
/// and Claude's questions behind a small button in the bottom-right corner. Used inside the Review tab and alone in a
/// window of its own. Below 720 px the actions go under the title. Sheets (picture viewer, questions, the delete
/// question) open over it.
/// </summary>
public partial class ReviewItemView : UserControl
{
    /// <summary>Narrower than this the actions go under the title (the item sits beside the list on a PC, so less than the page's 720).</summary>
    private const double Narrow = 560;
    private readonly ItemModel _item = null!;
    private bool _narrow;
    private bool _inWindow;
    private SheetHandle? _sheet;

    /// <summary>For the XAML compiler.</summary>
    public ReviewItemView() => InitializeComponent();

    /// <param name="inWindow">Alone in a window: "back to the tab" instead of ⧉.</param>
    /// <param name="showBack">In the tab on a phone: a back button to the list.</param>
    public ReviewItemView(ItemModel item, bool inWindow = false, bool showBack = false) : this()
    {
        _item = item;
        DataContext = item;
        BackButton.IsVisible = showBack;
        _inWindow = inWindow;
        PopOutButton.IsVisible = !inWindow && item.Page.WindowsSupported;
        ToTabButton.IsVisible = inWindow;
        AskIcon.Symbol = item.IsAnswered ? Symbol.CheckmarkCircle : Symbol.ChatHelp;
        item.CloseAsked += AskClose;
        item.SaveAsked += AskSaveBig;
        item.DeleteAsked += AskDeleteSaved;
        BuildTabs();
        // A sheet belongs to this view: it goes when the view goes.
        DetachedFromVisualTree += (_, _) => _sheet?.Close();
    }

    public ItemModel Item => _item;

    /// <summary>The back button (in the tab, on a phone).</summary>
    public event Action? BackRequested;

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        var narrow = e.NewSize.Width < Narrow;
        var side = e.NewSize.Width >= SideAt;
        if (side != _side)
        {
            _side = side;
            if (AskPanel.IsVisible) PlaceQuestions();
            // Room to spare: Claude's waiting questions open on the right by themselves (unless Hùng folded them).
            else if (side && _item?.CanAnswer == true && !_closedByHand) Dispatcher.UIThread.Post(OpenQuestions);
        }
        if (narrow == _narrow && e.PreviousSize.Width > 0) return;
        _narrow = narrow;
        Classes.Set("narrow", narrow);
        Header.RowDefinitions = new RowDefinitions(narrow ? "Auto,Auto" : "Auto");
        // On a phone the actions go under the title, on the left.
        Grid.SetRow(Actions, narrow ? 1 : 0);
        Grid.SetColumn(Actions, narrow ? 1 : 2);
        Actions.HorizontalAlignment = HorizontalAlignment.Left;
        Actions.Margin = narrow ? new Thickness(0, 10, 0, 0) : default;
        AskButton.Margin = narrow ? new Thickness(0, 0, 12, 10) : new Thickness(0, 0, 24, 16);
        // A phone has no windows to open.
        PopOutButton.IsVisible = !_inWindow && !narrow && _item?.Page.WindowsSupported != false;
        if (_item is not null) ShowTab(_item.Tabs.First(t => t.Key == _item.Tab));
        if (AskPanel.IsVisible && !_side) AskPanel.MaxHeight = PanelHeight(e.NewSize.Height);
    }

    private void Back_Click(object? sender, RoutedEventArgs e) => BackRequested?.Invoke();

    private void Folder_Click(object? sender, RoutedEventArgs e) => OpenFolder(_item.Files.FolderOf(_item.Id));

    // ---- Claude's questions ----

    private void Ask_Click(object? sender, RoutedEventArgs e) => OpenQuestions();

    /// <summary>
    /// The questions in full, docked under the report: not a sheet over it, so Hùng reads the report while he answers.
    /// At most half the view high; it scrolls inside.
    /// </summary>
    public void OpenQuestions()
    {
        var view = new AskSheetView(_item);
        view.CloseRequested += () =>
        {
            _closedByHand = true;
            CloseQuestions();
        };
        AskScroll.Content = view;
        view.FontSize = _item.Page.TextSize;
        AskPanel.IsVisible = true;
        AskButton.IsVisible = false;
        PlaceQuestions();
        Motion.Enter(AskPanel);
        // The report's bottom room was for the corner button.
        ShowTab(_item.Tabs.First(t => t.Key == _item.Tab));
    }

    /// <summary>Wide enough for the questions as a bar on the right of the report, full height (not under it).</summary>
    private const double SideAt = 1040;

    private const double SideWidth = 380;

    private bool _side;
    private bool _closedByHand;

    /// <summary>Whether the questions sit on the right (tests).</summary>
    public bool QuestionsOnSide => _side && AskPanel.IsVisible;

    private void PlaceQuestions()
    {
        Grid.SetRow(AskPanel, _side ? 2 : 3);
        Grid.SetRowSpan(AskPanel, _side ? 2 : 1);
        Grid.SetColumn(AskPanel, _side ? 1 : 0);
        Grid.SetColumnSpan(AskPanel, _side ? 1 : 2);
        AskPanel.Width = _side ? SideWidth : double.NaN;
        AskPanel.Margin = _side ? new Thickness(16, 4, 0, 0) : new Thickness(0, 12, 0, 0);
        AskPanel.MaxHeight = _side ? double.PositiveInfinity : PanelHeight(Bounds.Height);
        (AskScroll.Content as AskSheetView)?.SetSide(_side);
    }

    /// <summary>At most half of what is under the header and tabs: the report keeps the other half.</summary>
    private double PanelHeight(double height) =>
        Math.Max(200, (height - Header.Bounds.Height - TabGroup.Bounds.Height - 40) * 0.5);

    private void CloseQuestions()
    {
        AskPanel.IsVisible = false;
        AskButton.IsVisible = _item.HasAsk;
        ShowTab(_item.Tabs.First(t => t.Key == _item.Tab));
    }

    /// <summary>Whether the questions are open (tests).</summary>
    public bool QuestionsOpen => AskPanel.IsVisible;

    // ---- tabs ----

    private void BuildTabs()
    {
        TabBar.Children.Clear();
        foreach (var tab in _item.Tabs)
        {
            var button = new RadioButton
            {
                Classes = { "seg" },
                GroupName = "ReviewTab" + _item.Id,
                Content = tab.Label,
                IsChecked = tab.Key == _item.Tab,
                Tag = tab,
            };
            button.IsCheckedChanged += (_, _) =>
            {
                if (button.IsChecked != true) return;
                _item.Tab = tab.Key;
                ShowTab(tab);
            };
            TabBar.Children.Add(button);
        }
        ShowTab(_item.Tabs.First(t => t.Key == _item.Tab));
    }

    /// <summary>Switches the open item to a tab by its key (Gallery stages).</summary>
    public void SelectTab(string key)
    {
        foreach (var button in TabBar.Children.OfType<RadioButton>())
            if (button.Tag is ReviewTab tab && tab.Key == key) button.IsChecked = true;
    }

    private void ShowTab(ReviewTab tab)
    {
        var item = _item;
        Control content = tab.Kind switch
        {
            ReviewTabKind.Report => Report(item),
            ReviewTabKind.Pictures => PictureWall(item),
            ReviewTabKind.Html => HtmlPage(tab.File!),
            _ => TextFile(item, tab.File!),
        };
        Motion.Enter(content);
        TabContent.Content = content;
    }

    /// <summary>A tab's content scrolls; with questions it keeps room under the last line for the corner button.</summary>
    private ScrollViewer Scroll(Control content)
    {
        var scroller = new ScrollViewer { Content = content, Padding = new Thickness(0, 0, 14, _item.HasAsk ? 76 : 14), HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        ScrollFade.SetEnabled(scroller, true);
        return scroller;
    }

    /// <summary>
    /// The longest line of text in a card: wider reads badly (65-75 characters). The card itself fills the view.
    /// </summary>
    private const double TextWidth = 920;

    /// <summary>
    /// A card that fills what is under the tabs, whatever the content's length; the content scrolls inside it, its
    /// text no wider than <see cref="TextWidth"/>.
    /// </summary>
    private Border Frame(Control content)
    {
        content.MaxWidth = TextWidth;
        content.HorizontalAlignment = HorizontalAlignment.Left;
        var side = _narrow ? 16 : 26;
        var scroller = new ScrollViewer
        {
            Content = content,
            Padding = new Thickness(side, _narrow ? 14 : 22, side - 8, _item.HasAsk && !AskPanel.IsVisible ? 76 : 22),
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        };
        ScrollFade.SetEnabled(scroller, true);
        return new Border { Classes = { "glass" }, Padding = new Thickness(0), Child = scroller };
    }

    private Control Report(ItemModel item)
    {
        var report = MarkdownView.Build(item.Blocks, item.Page.TextSize, name => item.Files.Picture(item.Id, name),
            name => item.Pictures.FirstOrDefault(p => p.Name == name) is { } picture ? () => OpenPicture(picture.Index) : null,
            missing: item.IsDownloading ? "Đang tải {0}…" : null);
        var cards = new StackPanel();
        // A saved item from another device: its files are on their way (the report reads already).
        if (item.IsDownloading)
        {
            var icon = Themed(new SymbolIcon { Symbol = Symbol.CloudArrowDown, FontSize = 18, Margin = new Thickness(0, 1, 10, 0), VerticalAlignment = VerticalAlignment.Top },
                ForegroundProperty, "HelmEyebrow");
            Motion.SetPulse(icon, true);
            var count = item.MissingFiles;
            cards.Children.Add(Card(icon, $"Đang tải {count} file của bản này từ máy khác… Báo cáo đọc được ngay, ảnh hiện khi tải xong."));
        }
        // What Helm could not bring in, above the report (never mixed into Claude's text).
        if (item.Item.Notes.Count > 0)
            cards.Children.Add(Card(
                Themed(new SymbolIcon { Symbol = Symbol.Warning, FontSize = 18, Margin = new Thickness(0, 1, 10, 0), VerticalAlignment = VerticalAlignment.Top }, ForegroundProperty, "HelmDanger"),
                string.Join(Environment.NewLine, item.Item.Notes)));
        if (cards.Children.Count == 0) return Frame(report);
        cards.Children.Add(report);
        return Frame(cards);
    }

    private static Border Card(Control icon, string text) => new()
    {
        Classes = { "glass" },
        Padding = new Thickness(16, 12),
        Margin = new Thickness(0, 0, 0, 16),
        Child = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*"),
            Children = { icon, Column(1, new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Classes = { "secondary" } }) },
        },
    };

    private Control PictureWall(ItemModel item)
    {
        var wall = new WrapPanel { ItemSpacing = 12, LineSpacing = 12 };
        foreach (var picture in item.Pictures)
        {
            var card = new Button
            {
                Classes = { "glass" },
                Width = _narrow ? double.NaN : 232,
                Padding = new Thickness(10),
                Content = new StackPanel
                {
                    Spacing = 8,
                    Children =
                    {
                        Themed(new Border
                        {
                            Height = 300,
                            CornerRadius = new CornerRadius(8),
                            ClipToBounds = true,
                            Child = new Image { Source = picture.Picture, Stretch = Stretch.Uniform },
                        }, Border.BackgroundProperty, "HelmGlassHover"),
                        new TextBlock { Text = picture.Label, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap, MaxLines = 2, TextTrimming = TextTrimming.CharacterEllipsis },
                        new TextBlock { Text = $"{picture.Name} · {picture.Size}", Classes = { "muted" }, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis },
                    },
                },
            };
            AutomationProperties.SetName(card, picture.Label);
            var index = picture.Index;
            card.Click += (_, _) => OpenPicture(index);
            wall.Children.Add(card);
        }
        return Scroll(wall);
    }

    /// <summary>
    /// An HTML page. The page itself shows in Helm's web view, an SDK 1.3 addition (a package may not ship one); until
    /// then the tab says so and opens it in the browser.
    /// </summary>
    private Control HtmlPage(ReviewFile file)
    {
        // The page itself, in Helm's web view (SDK 1.3): it sees only the item's folder, no network.
        if (_item.Page.WebPage?.Invoke(_item.Files.FolderOf(_item.Id), file.Name) is { } web)
            return new Border { Margin = new Thickness(0, 0, 0, _item.HasAsk ? 64 : 0), Child = web };
        var open = new Button { Classes = { "ghost" }, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center,
            Content = IconText(Symbol.Open, "Mở trong trình duyệt") };
        open.Click += (_, _) =>
        {
            OpenFile(Path.Combine(_item.Files.FolderOf(_item.Id), file.Name));
        };
        return Scroll(new Border
        {
            Classes = { "glass" },
            Padding = new Thickness(22, 20),
            Child = new StackPanel
            {
                Spacing = 14,
                Children =
                {
                    new Grid
                    {
                        ColumnDefinitions = new ColumnDefinitions("Auto,*"),
                        Children =
                        {
                            Themed(new SymbolIcon { Symbol = Symbol.Globe, FontSize = 22, Margin = new Thickness(0, 2, 12, 0), VerticalAlignment = VerticalAlignment.Top }, ForegroundProperty, "HelmEyebrow"),
                            Column(1, new StackPanel
                            {
                                Spacing = 4,
                                Children =
                                {
                                    new TextBlock { Text = file.Caption ?? file.Name, FontSize = 16, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap },
                                    new TextBlock { Text = $"{file.Name} · {ReviewViewModel.Size(file.Size)}", Classes = { "muted" }, FontSize = 12 },
                                    new TextBlock { Text = "Trang hiện ngay trong tab này, cuộn và bấm được, khi Helm có khung web dùng chung (SDK 1.3). Trang chỉ thấy file của bản này, không có mạng trừ khi Anh cho phép.",
                                        Classes = { "secondary" }, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) },
                                },
                            }),
                        },
                    },
                    open,
                },
            },
        });
    }

    private Control TextFile(ItemModel item, ReviewFile file)
    {
        var text = item.Files.Text(item.Id, file.Name) ?? "";
        var copy = new Button { Classes = { "chip" }, Content = new SymbolIcon { Symbol = Symbol.Copy, FontSize = 16 }, VerticalAlignment = VerticalAlignment.Top };
        ToolTip.SetTip(copy, "Chép");
        AutomationProperties.SetName(copy, "Chép nội dung");
        copy.Click += async (_, _) =>
        {
            if (TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard) await clipboard.SetTextAsync(text);
        };
        return Scroll(new Border
        {
            Classes = { "glass" },
            Padding = new Thickness(18, 14),
            Child = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("*,Auto"),
                Children =
                {
                    new SelectableTextBlock { Text = text, FontFamily = new FontFamily("Cascadia Mono, Consolas, monospace"), FontSize = 12.5, TextWrapping = TextWrapping.Wrap },
                    Column(1, copy),
                },
            },
        });
    }

    // ---- pictures ----

    /// <summary>Opens the open item's picture <paramref name="index"/> in the viewer.</summary>
    public void OpenPicture(int index)
    {
        var item = _item;
        if (item.Pictures.Count == 0) return;
        _sheet?.Close();
        var height = Math.Max(240, Bounds.Height - 230);
        var viewer = new PictureViewer(item.Pictures, index, height);
        var sheet = Sheet.Show(this, viewer, width: Math.Min(1100, Math.Max(360, Bounds.Width - 120)));
        viewer.CloseRequested += () => sheet?.Close();
        _sheet = sheet;
    }

    // ---- closing a temporary item ----

    // ---- a saved item: its menu, deleting it everywhere; saving a big one ----

    private void Saved_Click(object? sender, RoutedEventArgs e)
    {
        var delete = new MenuItem
        {
            Header = "Xoá khỏi mọi máy",
            Icon = Themed(new SymbolIcon { Symbol = Symbol.Delete, FontSize = 16 }, ForegroundProperty, "HelmDanger"),
        };
        delete.Bind(ForegroundProperty, delete.GetResourceObservable("HelmDanger"));
        delete.Click += (_, _) => _item.DeleteSavedCommand.Execute(null);
        var menu = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedRight, Items = { delete } };
        menu.ShowAt(SavedButton);
    }

    /// <summary>"Xoá khỏi mọi máy" (Gallery stage: the question).</summary>
    public void AskDeleteSaved()
    {
        var item = _item;
        _sheet?.Close();
        var cancel = new Button { Classes = { "ghost" }, Content = "Huỷ", MinWidth = 80 };
        var delete = new Button { Classes = { "pill" }, Content = "Xoá", MinWidth = 96 };
        SheetHandle? handle = null;
        cancel.Click += (_, _) => handle?.Close();
        delete.Click += (_, _) =>
        {
            handle?.Close();
            item.Page.Delete(item.Id);
        };
        handle = Sheet.Show(this, Question("Xoá bản đã lưu này?",
            $"\"{item.Title}\" ({ReviewViewModel.Size(item.Item.Size)}) sẽ bị xoá khỏi mọi máy đã đồng bộ, cả báo cáo, câu trả lời và các file. Không lấy lại được.",
            null, cancel, delete), 420);
        _sheet = handle;
    }

    /// <summary>Lưu on an item over 50 MB (Gallery stage: the question).</summary>
    public void AskSaveBig()
    {
        var item = _item;
        _sheet?.Close();
        var cancel = new Button { Classes = { "ghost" }, Content = "Huỷ", MinWidth = 80 };
        var save = new Button { Classes = { "pill" }, Content = "Lưu", MinWidth = 96 };
        SheetHandle? handle = null;
        cancel.Click += (_, _) => handle?.Close();
        save.Click += (_, _) =>
        {
            handle?.Close();
            item.SaveAnyway();
        };
        handle = Sheet.Show(this, Question($"Lưu bản {ReviewViewModel.Size(item.Item.Size)} này?",
            "Bản đã lưu được tải lên và đồng bộ sang các máy khác, tính vào dung lượng đồng bộ. Bản này lớn: có thể mất một lúc và chiếm nhiều chỗ.",
            null, cancel, save), 420);
        _sheet = handle;
    }

    private static StackPanel Question(string title, string message, Control? extra, params Button[] buttons)
    {
        var body = new StackPanel
        {
            Spacing = 16,
            Children =
            {
                new StackPanel
                {
                    Spacing = 6,
                    Children =
                    {
                        new TextBlock { Text = title, FontSize = 18, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap },
                        new TextBlock { Text = message, Classes = { "secondary" }, FontSize = 14, TextWrapping = TextWrapping.Wrap },
                    },
                },
            },
        };
        if (extra is not null) body.Children.Add(extra);
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
        foreach (var button in buttons) row.Children.Add(button);
        body.Children.Add(row);
        return body;
    }

    private void AskClose()
    {
        var item = _item;
        _sheet?.Close();
        var pictures = item.Pictures.Count;
        var pages = item.Item.Files.Count(f => f.Kind == ReviewFileKind.Html);
        var others = item.Item.Files.Count - pictures - pages;
        var what = string.Join(", ", new[]
        {
            pictures > 0 ? $"{pictures} ảnh" : null,
            pages > 0 ? $"{pages} trang HTML" : null,
            others > 0 ? $"{others} file khác" : null,
            "báo cáo",
        }.Where(s => s is not null));

        var dontAsk = new CheckBox { Content = "Không hỏi lại (đóng là xoá luôn)" };
        var cancel = new Button { Classes = { "ghost" }, Content = "Huỷ", MinWidth = 80 };
        var save = new Button { Classes = { "ghost" }, Content = "Lưu", MinWidth = 80 };
        var delete = new Button { Classes = { "pill" }, Content = "Xoá", MinWidth = 96 };
        SheetHandle? handle = null;
        cancel.Click += (_, _) => handle?.Close();
        save.Click += (_, _) =>
        {
            handle?.Close();
            item.Page.SaveAndClose(item.Id);
        };
        delete.Click += (_, _) =>
        {
            handle?.Close();
            if (dontAsk.IsChecked == true) item.Page.AskBeforeClose = false;
            item.Page.Delete(item.Id);
        };
        var body = new StackPanel
        {
            Spacing = 16,
            Children =
            {
                new StackPanel
                {
                    Spacing = 6,
                    Children =
                    {
                        new TextBlock { Text = "Xoá bản tạm này?", FontSize = 18, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap },
                        new TextBlock { Text = $"\"{item.Title}\" chưa lưu. Đóng sẽ xoá {what} ({ReviewViewModel.Size(item.Item.Size)}) khỏi máy này, không lấy lại được. Lưu thì giữ lại và đồng bộ sang các máy khác.",
                            Classes = { "secondary" }, FontSize = 14, TextWrapping = TextWrapping.Wrap },
                    },
                },
                dontAsk,
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Children = { cancel, save, delete } },
            },
        };
        handle = Sheet.Show(this, body, 420);
        _sheet = handle;
    }

    /// <summary>Đóng (Gallery stage: the question).</summary>
    public void RequestClose() => _item.CloseCommand.Execute(null);

    // ---- outside the page ----

    private async void OpenFolder(string path)
    {
        if (!Directory.Exists(path) || TopLevel.GetTopLevel(this)?.Launcher is not { } launcher) return;
        await launcher.LaunchUriAsync(new Uri(path));
    }

    private async void OpenFile(string path)
    {
        if (!File.Exists(path) || TopLevel.GetTopLevel(this)?.Launcher is not { } launcher) return;
        await launcher.LaunchUriAsync(new Uri(path));
    }

    private static StackPanel IconText(Symbol symbol, string text) => new()
    {
        Orientation = Orientation.Horizontal,
        Spacing = 8,
        HorizontalAlignment = HorizontalAlignment.Center,
        Children = { new SymbolIcon { Symbol = symbol, FontSize = 16 }, new TextBlock { Text = text } },
    };

    /// <summary>A theme colour that follows light/dark.</summary>
    private static T Themed<T>(T control, AvaloniaProperty property, string key) where T : Control
    {
        control.Bind(property, control.GetResourceObservable(key));
        return control;
    }

    private static Control Column(int column, Control control)
    {
        Grid.SetColumn(control, column);
        return control;
    }
}
