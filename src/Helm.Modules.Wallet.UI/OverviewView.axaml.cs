using System.Collections.Specialized;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Helm.Core.Ui;

namespace Helm.Modules.Wallet.Ui;

/// <summary>
/// Tổng quan, the first tab of <see cref="WalletView"/>: a wall of upright cards (<see cref="WalletViewModel.OverviewItems"/>),
/// one thing each. A tap opens what the card is about. A card is moved by dragging it (a mouse at once, a finger after a
/// hold; a shorter touch scrolls or taps): the others make room, gliding to their new places, and the order is saved
/// when it is put down.
/// </summary>
public partial class OverviewView : UserControl
{
    private static readonly TimeSpan HoldTime = TimeSpan.FromMilliseconds(420);
    private const double Slop = 8;

    private readonly WalletViewModel? _viewModel;
    private readonly Action<WalletTab>? _openTab;
    private readonly Action<OverviewCard>? _openCard;
    private readonly DispatcherTimer _hold = new() { Interval = HoldTime };
    private Control? _pressed;
    private Control? _lifted;
    private Control? _lastSwap;
    private IPointer? _pointer;
    private Point _grab;
    private Point _pressedAt;
    private bool _dragged;
    private bool _entered;

    /// <summary>For the XAML loader and the previewer only.</summary>
    public OverviewView() => InitializeComponent();

    /// <summary>Where a carried card is dropped to become a home-screen widget (WalletView's, over the page); null: none.</summary>
    public Control? PinZone { get; init; }

    /// <summary>A card was lifted (null: put down).</summary>
    public event Action<OverviewCard?>? Carried;

    private bool OverPinZone(PointerEventArgs e) =>
        PinZone is { IsVisible: true } zone && new Rect(zone.Bounds.Size).Contains(e.GetPosition(zone));

    /// <param name="openCard">A bill or the add card: the sheets WalletView shows.</param>
    public OverviewView(WalletViewModel viewModel, Action<WalletTab> openTab, Action<OverviewCard> openCard)
    {
        _viewModel = viewModel;
        _openTab = openTab;
        _openCard = openCard;
        DataContext = viewModel;
        InitializeComponent();
        _hold.Tick += (_, _) => Lift();
        Wall.AddHandler(PointerPressedEvent, OnPressed, RoutingStrategies.Tunnel, handledEventsToo: true);
        Wall.AddHandler(PointerMovedEvent, OnMoved, RoutingStrategies.Tunnel, handledEventsToo: true);
        Wall.AddHandler(PointerReleasedEvent, OnReleased, RoutingStrategies.Tunnel, handledEventsToo: true);
        Wall.AddHandler(PointerCaptureLostEvent, (_, _) => Drop(), RoutingStrategies.Bubble, handledEventsToo: true);
        Wall.AddHandler(Button.ClickEvent, OnCardClick);
        AttachedToVisualTree += (_, _) =>
        {
            viewModel.OverviewItems.CollectionChanged += OnItemsChanged;
            viewModel.OverviewRefreshed += OnRefreshed;
            Sync();
            EnterCards();
        };
        DetachedFromVisualTree += (_, _) =>
        {
            viewModel.OverviewItems.CollectionChanged -= OnItemsChanged;
            viewModel.OverviewRefreshed -= OnRefreshed;
            Drop();
        };
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        FirstRunSteps.Columns = e.NewSize.Width < 620 ? 1 : 3;
        Wall.MinCellWidth = e.NewSize.Width < 620 ? 140 : 170;
        Wall.Spacing = e.NewSize.Width < 620 ? 12 : 16;
    }

    private IEnumerable<Control> Cards => Wall.Children;

    private static OverviewCard? CardOf(Control control) => control.DataContext as OverviewCard;

    private void OnRefreshed()
    {
        if (_lifted is null && _resizing is null) Sync();
    }

    private void OnItemsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        // While a card is carried the wall is the user's; it is put in step on the drop.
        if (_lifted is null) Dispatcher.UIThread.Post(Sync);
    }

    /// <summary>The wall's cards in the view model's order; a card that came or went glides or grows.</summary>
    private void Sync()
    {
        if (_viewModel is null) return;
        var items = _viewModel.OverviewItems.ToList();
        var existing = Cards.ToDictionary(c => CardOf(c)!, c => c);
        // A size changed elsewhere (another device, the settings) shows even when the order is the same.
        foreach (var (item, box) in existing) ApplySize(box, item);
        if (existing.Keys.SequenceEqual(items)) return;
        var before = existing.ToDictionary(p => p.Value, p => p.Value.Bounds.Position);
        Wall.Children.Clear();
        foreach (var item in items)
        {
            if (existing.TryGetValue(item, out var kept)) ApplySize(kept, item);
            if (!existing.TryGetValue(item, out var control))
            {
                control = Container(item);
                if (_entered) Dispatcher.UIThread.Post(() => Motion.Enter(control, 0.9), DispatcherPriority.Loaded);
            }
            Wall.Children.Add(control);
        }
        if (!_entered || before.Count == 0) return;
        Wall.UpdateLayout();
        foreach (var (control, was) in before)
        {
            if (control.Parent is null) continue;
            var delta = was - control.Bounds.Position;
            Motion.SlideFrom(control, delta.X, delta.Y);
        }
    }

    /// <summary>A card on the wall: the card, and the grip in its bottom right corner that resizes it.</summary>
    private Control Container(OverviewCard item)
    {
        var panel = new Panel { DataContext = item, Classes = { "cardbox" } };
        panel.Children.Add(new ContentControl { Content = item });
        if (item.CanMove)
        {
            var grip = new Border
            {
                Classes = { "resize" },
                Width = 28,
                Height = 28,
                HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right,
                VerticalAlignment = Avalonia.Layout.VerticalAlignment.Bottom,
                Background = Brushes.Transparent,
                Cursor = new Cursor(StandardCursorType.BottomRightCorner),
                Child = new FluentIcons.Avalonia.SymbolIcon
                {
                    Symbol = FluentIcons.Common.Symbol.ArrowMaximize,
                    FontSize = 13,
                    Margin = new Thickness(0, 0, 4, 4),
                    HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right,
                    VerticalAlignment = Avalonia.Layout.VerticalAlignment.Bottom,
                },
            };
            ToolTip.SetTip(grip, "Kéo để đổi kích thước");
            Avalonia.Automation.AutomationProperties.SetName(grip, "Đổi kích thước thẻ");
            grip.PointerPressed += (_, e) => BeginResize(panel, e);
            grip.PointerMoved += (_, e) => Resize(panel, e);
            grip.PointerReleased += (_, e) => EndResize(panel, item, e);
            grip.PointerCaptureLost += (_, _) => _resizing = null;
            panel.Children.Add(grip);
        }
        ApplySize(panel, item);
        return panel;
    }

    private void ApplySize(Control panel, OverviewCard item)
    {
        if (_viewModel is null) return;
        var (cols, rows) = _viewModel.CardSize(item);
        SetSpan(panel, cols, rows);
    }

    /// <summary>A card's cells, and the classes its layout follows: w2 (two wide or more), h2 (two tall or more), roomy (either).</summary>
    private static void SetSpan(Control panel, int cols, int rows)
    {
        CardWall.SetColumnSpan(panel, cols);
        CardWall.SetRowSpan(panel, rows);
        panel.Classes.Set("w2", cols >= 2);
        panel.Classes.Set("h2", rows >= 2);
        panel.Classes.Set("roomy", cols >= 2 || rows >= 2);
    }

    // ---- Resizing a card: drag its corner; it snaps to whole cells and the others make room --------------------------

    private (Point At, int Cols, int Rows)? _resizing;

    private void BeginResize(Control panel, PointerPressedEventArgs e)
    {
        if (!IsEffectivelyEnabled) return;
        _resizing = (e.GetPosition(Wall), CardWall.GetColumnSpan(panel), CardWall.GetRowSpan(panel));
        e.Pointer.Capture(e.Source as IInputElement);
        e.Handled = true;
    }

    private void Resize(Control panel, PointerEventArgs e)
    {
        if (_resizing is not { } start) return;
        e.Handled = true;
        var (columns, w, h) = Wall.LastCell;
        var delta = e.GetPosition(Wall) - start.At;
        var cols = Math.Clamp(start.Cols + (int)Math.Round(delta.X / (w + Wall.Spacing)), 1, Math.Min(columns, WalletViewModel.MaxCardCells));
        var rows = Math.Clamp(start.Rows + (int)Math.Round(delta.Y / (h + Wall.Spacing)), 1, WalletViewModel.MaxCardCells);
        if (cols == CardWall.GetColumnSpan(panel) && rows == CardWall.GetRowSpan(panel)) return;
        var before = Cards.ToDictionary(c => c, c => c.Bounds);
        SetSpan(panel, cols, rows);
        Wall.UpdateLayout();
        foreach (var other in Cards)
        {
            if (!before.TryGetValue(other, out var was)) continue;
            var d = was.Position - other.Bounds.Position;
            Motion.SlideFrom(other, d.X, d.Y);
        }
    }

    private void EndResize(Control panel, OverviewCard item, PointerReleasedEventArgs e)
    {
        if (_resizing is null) return;
        _resizing = null;
        e.Pointer.Capture(null);
        e.Handled = true;
        _viewModel?.ResizeCard(item, CardWall.GetColumnSpan(panel), CardWall.GetRowSpan(panel));
    }

    /// <summary>The first time the tab shows, the cards come in one after another.</summary>
    private void EnterCards()
    {
        if (_entered) return;
        _entered = true;
        var i = 0;
        foreach (var card in Cards.ToList())
        {
            card.Opacity = 0;
            var delay = TimeSpan.FromMilliseconds(30 + 55 * Math.Min(i++, 12));
            DispatcherTimer.RunOnce(() =>
            {
                card.Opacity = 1;
                Motion.Enter(card, 0.9);
            }, delay);
        }
    }

    private void Suggest_Click(object? sender, RoutedEventArgs e) => _viewModel?.SortOverviewBySuggestion();

    /// <summary>A tap on a card opens what it is about (never after a drag).</summary>
    private void OnCardClick(object? sender, RoutedEventArgs e)
    {
        if (_viewModel is null || e.Source is not Button { DataContext: OverviewCard card }) return;
        e.Handled = true;
        if (_dragged)
        {
            _dragged = false;
            return;
        }
        switch (card)
        {
            case SpentCard:
                _viewModel.FilterIndex = 1;
                _openTab?.Invoke(WalletTab.Transactions);
                break;
            case IncomeCard:
                _viewModel.FilterIndex = 2;
                _openTab?.Invoke(WalletTab.Transactions);
                break;
            case MoneyCard:
                _openTab?.Invoke(WalletTab.Checks);
                break;
            case NetCard or FundsLeftCard:
                _openTab?.Invoke(WalletTab.Insights);
                break;
            case ToTagCard t:
                if (t.IsDone) _openTab?.Invoke(WalletTab.Transactions);
                else _viewModel.OpenToCategorizeCommand.Execute(null);
                break;
            case FundCard f:
                f.Fund.OpenCommand.Execute(null);
                break;
            case GoalCard g:
                g.Goal.OpenCommand.Execute(null);
                break;
            default:
                _openCard?.Invoke(card);
                break;
        }
    }

    // ---- Moving a card --------------------------------------------------------------------------------------------

    private void OnPressed(object? sender, PointerPressedEventArgs e)
    {
        Drop();
        _dragged = false;
        if (!IsEffectivelyEnabled || e.Source is not Visual source || OnResizeGrip(source) || ContainerOf(source) is not { } card || CardOf(card) is not { CanMove: true }) return;
        _pressed = card;
        _pointer = e.Pointer;
        _pressedAt = e.GetPosition(Wall);
        _grab = _pressedAt - card.Bounds.Position;
        if (e.Pointer.Type != PointerType.Mouse) _hold.Start();
    }

    private void OnMoved(object? sender, PointerEventArgs e)
    {
        var at = e.GetPosition(Wall);
        if (_lifted is null)
        {
            if (_pressed is null || Distance(at, _pressedAt) <= Slop) return;
            // A mouse held and moved: lift now. A finger moving before the hold: a scroll.
            if (e.Pointer.Type == PointerType.Mouse && e.GetCurrentPoint(Wall).Properties.IsLeftButtonPressed) Lift();
            else Cancel();
            if (_lifted is null) return;
        }
        e.Handled = true;
        PinZone?.Classes.Set("hot", OverPinZone(e));
        // A card under the pointer (not the one just swapped with, until the pointer leaves it): take its place.
        var target = Cards.FirstOrDefault(c => !ReferenceEquals(c, _lifted) && CardOf(c)?.CanMove == true && c.Bounds.Contains(at));
        if (target is null) _lastSwap = null;
        else if (!ReferenceEquals(target, _lastSwap))
        {
            _lastSwap = target;
            MoveTo(_lifted, Wall.Children.IndexOf(target));
        }
        Follow(at);
    }

    private void OnReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_lifted is null)
        {
            Cancel();
            return;
        }
        // The release ends the drag: the card's button must not take it as a tap.
        e.Handled = true;
        _dragged = true;
        var pin = OverPinZone(e) && _lifted is { } carried ? CardOf(carried) : null;
        Drop();
        if (pin is not null) _viewModel?.PinCard(pin);
    }

    private void Lift()
    {
        _hold.Stop();
        if (_pressed is null) return;
        _lifted = _pressed;
        _lifted.ZIndex = 10;
        _lifted.Opacity = 0.94;
        SetLifted(_lifted, true);
        Carried?.Invoke(CardOf(_lifted));
        _pointer?.Capture(Wall);
        Follow(_pressedAt);
    }

    private static void SetLifted(Control card, bool on)
    {
        foreach (var border in card.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("ovcard")).Take(1)) border.Classes.Set("lifted", on);
    }

    /// <summary>The carried card sits under the pointer where it was grabbed, a little bigger and tilted.</summary>
    private void Follow(Point at)
    {
        if (_lifted is null) return;
        var offset = at - _grab - _lifted.Bounds.Position;
        _lifted.RenderTransformOrigin = RelativePoint.Center;
        _lifted.RenderTransform = new TransformGroup
        {
            Children = { new ScaleTransform(1.05, 1.05), new RotateTransform(-2), new TranslateTransform(offset.X, offset.Y) },
        };
    }

    /// <summary>Puts <paramref name="card"/> at <paramref name="index"/>; every other card that moved glides to its new place.</summary>
    private void MoveTo(Control card, int index)
    {
        var before = Cards.ToDictionary(c => c, c => c.Bounds.Position);
        Wall.Children.Remove(card);
        Wall.Children.Insert(Math.Clamp(index, 0, Wall.Children.Count), card);
        Wall.UpdateLayout();
        foreach (var other in Cards)
        {
            if (ReferenceEquals(other, card) || !before.TryGetValue(other, out var was)) continue;
            var delta = was - other.Bounds.Position;
            Motion.SlideFrom(other, delta.X, delta.Y);
        }
    }

    /// <summary>Puts the carried card down in the place it has taken, and keeps the order.</summary>
    private void Drop()
    {
        _hold.Stop();
        var card = _lifted;
        _lifted = null;
        _pressed = null;
        _lastSwap = null;
        if (_pointer?.Captured == Wall) _pointer.Capture(null);
        _pointer = null;
        if (card is null) return;
        // It lands from where it was carried to its place.
        var shown = card.RenderTransform is TransformGroup { Children: [_, _, TranslateTransform t] } ? new Vector(t.X, t.Y) : default;
        card.RenderTransform = null;
        card.ZIndex = 0;
        card.Opacity = 1;
        SetLifted(card, false);
        Carried?.Invoke(null);
        Motion.SlideFrom(card, shown.X, shown.Y, TimeSpan.FromMilliseconds(220));
        if (CardOf(card) is { } item) _viewModel?.MoveOverviewCard(item.Key, Wall.Children.IndexOf(card));
    }

    private void Cancel()
    {
        _hold.Stop();
        _pressed = null;
        _pointer = null;
    }

    private static bool OnResizeGrip(Visual source)
    {
        for (var v = source; v is not null; v = v.GetVisualParent())
            if (v is Border b && b.Classes.Contains("resize")) return true;
        return false;
    }

    private Control? ContainerOf(Visual source)
    {
        for (var v = source; v is not null; v = v.GetVisualParent())
            if (v is Control c && ReferenceEquals(c.Parent, Wall)) return c;
        return null;
    }

    private static double Distance(Point a, Point b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
}
