using Avalonia.Controls;
using Helm.Core.Ui;

namespace Helm.Deploy.Ui;

/// <summary>
/// General → Phát hành: what the part is for, then one token card per gate (the real repository; the test repository
/// for a Deploy tool in developer mode).
/// </summary>
public sealed class ReleasePartView : UserControl
{
    public ReleasePartView(IReadOnlyList<ReleaseSetupModel> gates, IHandInputGuard? guard)
    {
        var panel = new StackPanel { Spacing = 14 };
        panel.Children.Add(new TextBlock
        {
            Classes = { "muted" },
            TextWrapping = Avalonia.Media.TextWrapping.Wrap,
            Text = "Helm duyệt bản phát hành thay cho nút Approve trên GitHub. Token nằm trên máy này, khoá bằng hình 9 chấm: " +
                   "mỗi lô (Helm và các tool) chỉ vẽ một lần. Sai 5 lần thì token bị xoá. Không đồng bộ sang máy khác.",
        });
        foreach (var gate in gates) panel.Children.Add(new ReleaseSetupView(gate, guard));
        Content = panel;
    }
}
