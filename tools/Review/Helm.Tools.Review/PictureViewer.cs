using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using FluentIcons.Avalonia;
using FluentIcons.Common;

namespace Helm.Tools.Review;

/// <summary>
/// The pictures of an item, one at a time, in a sheet: fit or 100 %, the wheel zooms where the pointer is, a drag pans,
/// ← → (or the buttons) for the others, Esc closes (the sheet does).
/// </summary>
public sealed class PictureViewer : UserControl
{
    private const double MaxZoom = 8;
    private readonly IReadOnlyList<PictureModel> _pictures;
    private readonly Image _image = new() { Stretch = Stretch.Uniform };
    private readonly Border _area;
    private readonly TextBlock _title = new() { FontSize = 16, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _meta = new() { Classes = { "muted" }, FontSize = 12 };
    private readonly Button _previous;
    private readonly Button _next;
    private readonly ScaleTransform _scale = new();
    private readonly TranslateTransform _move = new();
    private int _index;
    private double _zoom = 1;
    private Point? _dragFrom;

    public event Action? CloseRequested;

    public PictureViewer(IReadOnlyList<PictureModel> pictures, int index, double height)
    {
        _pictures = pictures;
        Focusable = true;
        _image.RenderTransformOrigin = RelativePoint.Center;
        _image.RenderTransform = new TransformGroup { Children = { _scale, _move } };
        _area = new Border
        {
            Height = height,
            CornerRadius = new CornerRadius(12),
            ClipToBounds = true,
            Background = Brushes.Transparent,
            Cursor = new Cursor(StandardCursorType.SizeAll),
            Child = _image,
        };
        _area.PointerWheelChanged += Area_Wheel;
        _area.PointerPressed += Area_Pressed;
        _area.PointerMoved += Area_Moved;
        _area.PointerReleased += (_, _) => _dragFrom = null;
        _area.DoubleTapped += (_, _) => Fit();

        _previous = Chip(Symbol.ChevronLeft, "Ảnh trước (←)", () => Show(_index - 1));
        _next = Chip(Symbol.ChevronRight, "Ảnh sau (→)", () => Show(_index + 1));
        var fit = Chip(Symbol.ArrowMinimize, "Vừa khung (nhấp đúp)", Fit);
        var actual = new Button { Classes = { "chip" }, Content = "100 %", Padding = new Thickness(10, 0) };
        ToolTip.SetTip(actual, "Kích thước thật");
        actual.Click += (_, _) => Actual();
        var close = Chip(Symbol.Dismiss, "Đóng (Esc)", () => CloseRequested?.Invoke());

        var header = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        header.Children.Add(new StackPanel { Spacing = 2, Margin = new Thickness(0, 0, 12, 0), Children = { _title, _meta } });
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Top, Children = { _previous, _next, fit, actual, close } };
        Grid.SetColumn(buttons, 1);
        header.Children.Add(buttons);

        Content = new StackPanel { Spacing = 12, Children = { header, _area } };
        Show(index);
        AttachedToVisualTree += (_, _) => Focus();
    }

    private static Button Chip(Symbol symbol, string tip, Action click)
    {
        var button = new Button { Classes = { "chip" }, Content = new SymbolIcon { Symbol = symbol, FontSize = 16 } };
        ToolTip.SetTip(button, tip);
        AutomationProperties.SetName(button, tip);
        button.Click += (_, _) => click();
        return button;
    }

    private void Show(int index)
    {
        if (_pictures.Count == 0) return;
        _index = (index + _pictures.Count) % _pictures.Count;
        var picture = _pictures[_index];
        _image.Source = picture.Picture;
        _title.Text = picture.Label;
        var pixels = picture.Picture is { } b ? $" · {b.PixelSize.Width}×{b.PixelSize.Height}" : "";
        _meta.Text = $"{_index + 1} / {_pictures.Count} · {picture.Name}{pixels} · {picture.Size}";
        _previous.IsEnabled = _next.IsEnabled = _pictures.Count > 1;
        Fit();
    }

    private void Fit() => Set(1, default);

    /// <summary>One picture pixel per screen pixel.</summary>
    private void Actual()
    {
        if (_image.Source is not { } source || _image.Bounds.Width <= 0) return;
        var scaling = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;
        Set(Math.Clamp(source.Size.Width / scaling / _image.Bounds.Width, 1, MaxZoom), default);
    }

    private void Set(double zoom, Vector offset)
    {
        _zoom = zoom;
        _scale.ScaleX = _scale.ScaleY = zoom;
        _move.X = zoom <= 1 ? 0 : offset.X;
        _move.Y = zoom <= 1 ? 0 : offset.Y;
    }

    private void Area_Wheel(object? sender, PointerWheelEventArgs e)
    {
        var zoom = Math.Clamp(_zoom * Math.Pow(1.2, e.Delta.Y), 1, MaxZoom);
        // Keep the spot under the pointer where it is.
        var center = new Point(_image.Bounds.Width / 2, _image.Bounds.Height / 2);
        var q = e.GetPosition(_image.Parent as Visual ?? _image) - _image.Bounds.Position;
        var p = (q - center - new Vector(_move.X, _move.Y)) / _zoom;
        var offset = q - center - p * zoom;
        Set(zoom, new Vector(offset.X, offset.Y));
        e.Handled = true;
    }

    private void Area_Pressed(object? sender, PointerPressedEventArgs e)
    {
        if (_zoom > 1) _dragFrom = e.GetPosition(_area);
    }

    private void Area_Moved(object? sender, PointerEventArgs e)
    {
        if (_dragFrom is not { } from) return;
        var at = e.GetPosition(_area);
        _move.X += at.X - from.X;
        _move.Y += at.Y - from.Y;
        _dragFrom = at;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Left:
                Show(_index - 1);
                e.Handled = true;
                break;
            case Key.Right:
                Show(_index + 1);
                e.Handled = true;
                break;
        }
        base.OnKeyDown(e);
    }
}
