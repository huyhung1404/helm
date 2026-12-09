using Avalonia.Controls;
using Avalonia.Interactivity;

namespace Helm.Tools.Review;

/// <summary>
/// Claude's questions of an item, in full, docked under the report; Gửi cho Claude sends every reply at once. Its text
/// follows the panel's font size (Cài đặt → Cỡ chữ).
/// </summary>
public partial class AskSheetView : UserControl
{
    public AskSheetView() => InitializeComponent();

    public AskSheetView(ItemModel item) : this() => DataContext = item;

    public event Action? CloseRequested;

    private void Close_Click(object? sender, RoutedEventArgs e) => CloseRequested?.Invoke();

    // The command ran first: once sent, the sheet has done its job.
    private void Send_Click(object? sender, RoutedEventArgs e) => CloseRequested?.Invoke();
}
