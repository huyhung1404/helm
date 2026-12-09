using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;

namespace Helm.Tools.Review;

/// <summary>
/// Claude's questions of an item, in full, docked under the report; Gửi cho Claude sends every reply at once and puts
/// the message for the Claude session on the clipboard (Hùng pastes it there). Its text follows the panel's font size
/// (Cài đặt → Cỡ chữ).
/// </summary>
public partial class AskSheetView : UserControl
{
    private readonly ItemModel? _item;

    public AskSheetView()
    {
        InitializeComponent();
        // In a box: Enter sends, Shift+Enter starts a new line (tunnel: before the box takes Enter as a new line).
        AddHandler(KeyDownEvent, OnKeyDownInBox, RoutingStrategies.Tunnel);
    }

    public AskSheetView(ItemModel item) : this()
    {
        _item = item;
        DataContext = item;
        item.Sending += OnSending;
        DetachedFromVisualTree += (_, _) => item.Sending -= OnSending;
    }

    public event Action? CloseRequested;

    /// <summary>On the right of the report the fold button points right (the bar goes that way), under it down.</summary>
    public void SetSide(bool side) => CloseIcon.Symbol = side ? FluentIcons.Common.Symbol.ChevronRight : FluentIcons.Common.Symbol.ChevronDown;

    /// <summary>The last message put on the clipboard (tests).</summary>
    public string? Copied { get; private set; }

    private void OnKeyDownInBox(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || e.Source is not TextBox || e.KeyModifiers.HasFlag(KeyModifiers.Shift)) return;
        e.Handled = true;
        if (_item?.SendCommand.CanExecute(null) == true) _item.SendCommand.Execute(null);
    }

    private void Close_Click(object? sender, RoutedEventArgs e) => CloseRequested?.Invoke();

    // "Khác" picked: its box shows, and the cursor goes there.
    private void Note_PropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == IsVisibleProperty && e.NewValue is true && sender is TextBox { DataContext: QuestionModel { HasChoices: true } } box)
            Avalonia.Threading.Dispatcher.UIThread.Post(() => box.Focus());
    }

    // Called before the answer is booked (which refreshes the page): the clipboard is taken while the sheet is on screen.
    private async void OnSending(string prompt)
    {
        // A Claude session waits for this answer (review_wait): it gets it by itself, nothing to copy or say.
        if (_item?.IsAwaited == true)
        {
            CloseRequested?.Invoke();
            return;
        }
        var copy = Copy(prompt);
        CloseRequested?.Invoke();
        _item?.Page.Notice("Đã chép lời nhắn vào clipboard: dán vào session Claude để Claude làm tiếp.");
        await copy;
    }

    private async void CopyAgain_Click(object? sender, RoutedEventArgs e)
    {
        if (_item?.Page.PromptFor(_item.Id) is { } prompt) await Copy(prompt);
    }

    private async Task Copy(string text)
    {
        if (text.Length == 0) return;
        Copied = text;
        if (TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard) return;
        try
        {
            await clipboard.SetTextAsync(text);
        }
        catch (Exception)
        {
            // Another app holds the clipboard: the answer is sent anyway, and "Chép lại lời nhắn" tries again.
        }
    }
}
