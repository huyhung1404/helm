using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Helm.Core.Ui;

namespace Helm.Tools.Review;

/// <summary>
/// Review's page: one tab per project, its items on the left, the open one beside them (<see cref="ReviewItemView"/>).
/// Below 720 px (a phone) the list and the item take turns, with a back button. The gear opens Review's settings.
/// </summary>
public partial class ReviewView : UserControl
{
    private const double Narrow = 720;
    private bool _narrow;
    private bool _showDetail;
    private bool _buildingProjects;
    private SheetHandle? _sheet;

    /// <summary>For the XAML compiler; Helm makes the page with its view model.</summary>
    public ReviewView() => InitializeComponent();

    public ReviewView(ReviewViewModel model) : this()
    {
        DataContext = model;
        model.PropertyChanged += Model_PropertyChanged;
        model.FolderRequested += OpenFolder;
        model.NoticeRequested += OnNotice;
        AddHandler(PointerPressedEvent, (_, e) => _pressMods = e.KeyModifiers, RoutingStrategies.Tunnel, handledEventsToo: true);
        _showDetail = model.Current is not null;
        model.Projects.CollectionChanged += (_, _) => BuildProjects();
        BuildProjects();
        ShowItem();
        DetachedFromVisualTree += (_, _) =>
        {
            _sheet?.Close();
            // The model lives as long as the tool; a page is made each time the tab opens.
            model.PropertyChanged -= Model_PropertyChanged;
            model.FolderRequested -= OpenFolder;
            model.NoticeRequested -= OnNotice;
        };
        AttachedToVisualTree += (_, _) =>
        {
            model.PropertyChanged -= Model_PropertyChanged;
            model.PropertyChanged += Model_PropertyChanged;
            model.FolderRequested -= OpenFolder;
            model.FolderRequested += OpenFolder;
            model.NoticeRequested -= OnNotice;
            model.NoticeRequested += OnNotice;
            ShowItem();
        };
    }

    private ReviewViewModel? Model => DataContext as ReviewViewModel;

    /// <summary>The open item's view (null: nothing open).</summary>
    public ReviewItemView? ItemView => DetailPart.Content as ReviewItemView;

    private void Model_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ReviewViewModel.Project)) CheckProject();
        if (e.PropertyName == nameof(ReviewViewModel.TextSize)) ShowItem();
        if (e.PropertyName == nameof(ReviewViewModel.HasItems)) ShowParts();
        if (e.PropertyName != nameof(ReviewViewModel.Current)) return;
        _showDetail = Model?.Current is not null;
        ShowItem();
    }

    private void ShowItem()
    {
        if (Model?.Current is not { } item)
        {
            DetailPart.Content = null;
            ShowParts();
            return;
        }
        var view = new ReviewItemView(item, inWindow: false, showBack: _narrow);
        view.BackRequested += () =>
        {
            _showDetail = false;
            ShowParts();
        };
        DetailPart.Content = view;
        ShowParts();
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        var narrow = e.NewSize.Width < Narrow;
        if (narrow == _narrow && e.PreviousSize.Width > 0) return;
        _narrow = narrow;
        Classes.Set("narrow", narrow);
        var margin = narrow ? new Thickness(16, 18, 16, 12) : new Thickness(40, 28, 40, 24);
        Page.Margin = margin;
        Page.ColumnDefinitions = new ColumnDefinitions(narrow ? "*" : "300,*");
        ListPart.Margin = narrow ? default : new Thickness(0, 0, 28, 0);
        Grid.SetColumn(DetailPart, narrow ? 0 : 1);
        Grid.SetColumn(NothingOpen, narrow ? 0 : 1);
        ShowItem();
    }

    private void ShowParts()
    {
        var open = Model?.Current is not null;
        var any = Model?.HasItems == true;
        // No items: the card in the middle (NoItems) replaces the list and its bar.
        ListPart.IsVisible = any && (!_narrow || !_showDetail || !open);
        DetailPart.IsVisible = open && (!_narrow || _showDetail);
        NothingOpen.IsVisible = !open && !_narrow && any;
    }

    // The keys held at the last press (a Click does not carry them).
    private KeyModifiers _pressMods;

    private void Item_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is not Control { DataContext: ItemCard card } || Model is not { } model) return;
        // Shift: a range, Ctrl: one more; on a PC only (a phone has no keys to hold).
        var shift = _pressMods.HasFlag(KeyModifiers.Shift);
        if (!_narrow && (shift || _pressMods.HasFlag(KeyModifiers.Control)))
        {
            model.Check(card.Id, range: shift);
            return;
        }
        model.ClearChecked();
        model.Open(card.Id);
        _showDetail = true;
        ShowParts();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key == Key.Escape && Model is { HasChecked: true } model)
        {
            model.ClearChecked();
            e.Handled = true;
        }
    }

    /// <summary>Đóng on the picked items: asks first when some are temporary (closing deletes those).</summary>
    private void CloseChecked_Click(object? sender, RoutedEventArgs e)
    {
        if (Model is not { } model) return;
        var temp = model.CheckedTemp;
        if (temp == 0 || !model.AskBeforeClose)
        {
            model.CloseChecked();
            return;
        }
        var saved = model.CheckedCount - temp;
        var cancel = new Button { Classes = { "ghost" }, Content = "Huỷ", MinWidth = 80 };
        var keep = new Button { Classes = { "ghost" }, Content = "Lưu hết", MinWidth = 96 };
        var delete = new Button { Classes = { "pill" }, Content = "Xoá", MinWidth = 96 };
        SheetHandle? handle = null;
        cancel.Click += (_, _) => handle?.Close();
        keep.Click += (_, _) =>
        {
            handle?.Close();
            model.SaveChecked();
        };
        delete.Click += (_, _) =>
        {
            handle?.Close();
            model.CloseChecked();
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
                        new TextBlock { Text = $"Xoá {temp} bản tạm?", FontSize = 18, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap },
                        new TextBlock
                        {
                            Text = $"Các bản tạm chưa lưu: đóng sẽ xoá báo cáo và file của chúng khỏi máy này, không lấy lại được."
                                + (saved > 0 ? $" {saved} bản đã lưu chỉ đóng lại, vẫn giữ." : ""),
                            Classes = { "secondary" }, FontSize = 14, TextWrapping = TextWrapping.Wrap,
                        },
                    },
                },
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Children = { cancel, keep, delete } },
            },
        };
        _sheet?.Close();
        handle = Sheet.Show(this, body, 420);
        _sheet = handle;
    }

    private void OnNotice(string text)
    {
        if (Content is Panel root) ReviewNotice.Show(root, text);
    }

    // ---- projects ----

    private void BuildProjects()
    {
        if (Model is not { } model) return;
        _buildingProjects = true;
        ProjectBar.Children.Clear();
        foreach (var project in model.Projects)
        {
            var button = new RadioButton
            {
                Classes = { "seg" },
                GroupName = "ReviewProject",
                Content = project.Label,
                IsChecked = project.Name == model.Project,
                Tag = project.Name,
            };
            ToolTip.SetTip(button, project.Waiting > 0 ? $"{project.Count} bản, {project.Waiting} chờ Anh trả lời" : $"{project.Count} bản");
            button.IsCheckedChanged += (_, _) =>
            {
                if (button.IsChecked != true || _buildingProjects) return;
                model.SelectProject(project.Name);
                _showDetail = false;
                ShowParts();
            };
            ProjectBar.Children.Add(button);
        }
        _buildingProjects = false;
    }

    /// <summary>The view model moved to another project (a new item came): its tab lights up.</summary>
    private void CheckProject()
    {
        _buildingProjects = true;
        foreach (var button in ProjectBar.Children.OfType<RadioButton>())
            button.IsChecked = (string?)button.Tag == Model?.Project;
        _buildingProjects = false;
    }

    // ---- settings ----

    private void Settings_Click(object? sender, RoutedEventArgs e) => OpenSettings();

    /// <summary>Review's settings, in a sheet over the page.</summary>
    public void OpenSettings()
    {
        if (Model is not { } model) return;
        _sheet?.Close();
        var view = new ReviewSettingsView(model);
        var sheet = Sheet.Show(this, view, width: 460);
        view.CloseRequested += () => sheet?.Close();
        _sheet = sheet;
    }

    // ---- outside the page ----

    private async void OpenFolder(string path)
    {
        if (!Directory.Exists(path) || TopLevel.GetTopLevel(this)?.Launcher is not { } launcher) return;
        await launcher.LaunchUriAsync(new Uri(path));
    }
}
