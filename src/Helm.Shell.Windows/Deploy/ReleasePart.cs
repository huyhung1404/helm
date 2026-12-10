using Avalonia.Controls;
using Avalonia.Layout;
using Helm.Deploy.Ui;
using Helm.General;

namespace Helm.Shell.Windows.Deploy;

/// <summary>
/// General → Phát hành on Windows: the real repository's token card, then the test repository (a field to name it, and
/// its own token card once named) for the Deploy tool in developer mode.
/// </summary>
internal static class ReleasePart
{
    public static void Attach(GeneralViewModel model, ReleaseGates gates)
    {
        if (model.ReleaseContent is not null) return;
        var real = new ReleaseSetupModel(gates.Real);
        var host = new StackPanel { Spacing = 14 };
        host.Children.Add(new ReleasePartView([real], gates.Guard));
        var sandbox = new ContentControl();
        host.Children.Add(Sandbox(gates, sandbox));
        host.Children.Add(sandbox);
        Fill(sandbox, gates);
        gates.SandboxChanged += (_, _) => Fill(sandbox, gates);
        model.AttachRelease(host);
        var section = model.Section("release");
        section.Summary = Summary(gates);
        model.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(GeneralViewModel.IsRelease) || !model.IsRelease) return;
            real.Restart();
            section.Summary = Summary(gates);
        };
    }

    private static string Summary(ReleaseGates gates) => gates.Real.IsConfigured ? "Đã đặt token" : "Chưa đặt token";

    private static void Fill(ContentControl host, ReleaseGates gates) =>
        host.Content = gates.Sandbox is { } sandbox ? new ReleaseSetupView(new ReleaseSetupModel(sandbox), gates.Guard) : null;

    private static Control Sandbox(ReleaseGates gates, ContentControl _)
    {
        var box = new TextBox { Classes = { "glass" }, Watermark = "owner/repo-thu", Text = gates.Sandbox?.Repository ?? "" };
        Avalonia.Automation.AutomationProperties.SetName(box, "Repo thử");
        var message = new TextBlock { Classes = { "muted" }, FontSize = 12, TextWrapping = Avalonia.Media.TextWrapping.Wrap };
        var save = new Button { Classes = { "ghost" }, Content = "Dùng repo này", HorizontalContentAlignment = HorizontalAlignment.Center };
        save.Click += (_, _) =>
        {
            var problem = gates.SetSandbox(box.Text ?? "");
            message.Text = problem ?? "Đã đặt repo thử: dán token riêng của nó ở thẻ dưới.";
        };
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 10 };
        row.Children.Add(box);
        Grid.SetColumn(save, 1);
        row.Children.Add(save);
        return new Border
        {
            Classes = { "glass" },
            Padding = new Avalonia.Thickness(18, 16),
            Child = new StackPanel
            {
                Spacing = 10,
                Children =
                {
                    new TextBlock { Classes = { "head" }, Text = "Repo thử cho chế độ dev" },
                    new TextBlock
                    {
                        Classes = { "muted" }, FontSize = 12, TextWrapping = Avalonia.Media.TextWrapping.Wrap,
                        Text = "Deploy chạy ở chế độ dev chỉ duyệt được trên repo này (có môi trường release với Anh là người duyệt). Không bao giờ là repo thật.",
                    },
                    row,
                    message,
                },
            },
        };
    }
}
