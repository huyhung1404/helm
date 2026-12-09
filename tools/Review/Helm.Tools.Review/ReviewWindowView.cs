using Avalonia;
using Avalonia.Controls;
using Helm.Core.Ui;

namespace Helm.Tools.Review;

/// <summary>
/// What a window of its own shows (the "Cửa sổ riêng" setting, or ⧉): Helm's backdrop and one item, nothing else. It
/// follows the item (an answer, a new showing) and asks to close when the item is closed or deleted. The window itself
/// comes from Helm (an SDK 1.3 addition: a tool opens a window through Helm, so it gets Helm's frame and theme).
/// </summary>
public sealed class ReviewWindowView : UserControl
{
    private readonly ReviewViewModel _page;
    private readonly string _id;
    private readonly Panel _root;
    private string _tab = "report";

    public ReviewWindowView(ReviewViewModel page, ItemModel item)
    {
        _page = page;
        _id = item.Id;
        _root = new Panel();
        _root.Children.Add(new Backdrop());
        Content = _root;
        Show(item);
        page.Changed += Reload;
        page.NoticeRequested += OnNotice;
        page.ItemClosed += id =>
        {
            if (id == _id) CloseRequested?.Invoke();
        };
        DetachedFromVisualTree += (_, _) =>
        {
            page.Changed -= Reload;
            page.NoticeRequested -= OnNotice;
        };
    }

    /// <summary>The window should close (the item was closed or deleted).</summary>
    public event Action? CloseRequested;

    /// <summary>The item's view (Gallery stages, tests).</summary>
    public ReviewItemView? ItemView => _root.Children.OfType<ReviewItemView>().FirstOrDefault();

    private void Show(ItemModel item)
    {
        if (ItemView is { } old)
        {
            _tab = old.Item.Tab;
            _root.Children.Remove(old);
        }
        item.Tab = item.Tabs.Any(t => t.Key == _tab) ? _tab : "report";
        _root.Children.Add(new ReviewItemView(item, inWindow: true) { Margin = new Thickness(28, 22, 28, 18) });
    }

    private void OnNotice(string text) => ReviewNotice.Show(_root, text);

    private void Reload()
    {
        if (_page.Model(_id) is { } item) Show(item);
    }
}
