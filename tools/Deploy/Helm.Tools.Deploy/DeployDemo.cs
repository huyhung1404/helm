namespace Helm.Tools.Deploy;

public enum DeployDemoStage
{
    /// <summary>A batch running: Helm building, Flow waiting for Helm, Keyboard's promotion done.</summary>
    Running,

    /// <summary>Nothing running: the next batch to pick, its checks.</summary>
    Next,

    /// <summary>A batch with a problem: a slow step and a refused approval.</summary>
    Problem,

    /// <summary>Every item done.</summary>
    Finished,
}

/// <summary>Made-up batches, versions and history for the Gallery and the view tests (no GitHub, no git).</summary>
public static class DeployDemo
{
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 9, 40, 0, TimeSpan.FromHours(7));

    public static BatchProgress Batch(DeployDemoStage stage) => stage switch
    {
        DeployDemoStage.Problem => new("Batch · 3 items", Now.AddMinutes(-21),
        [
            new("helm", "Helm v0.112.0", ItemKind.Helm, ItemStage.Building, 5, 11, "Build Android (arm64)", TimeSpan.FromMinutes(9),
                Usual: TimeSpan.FromMinutes(4), StepFor: TimeSpan.FromMinutes(11)),
            new("flow", "Flow 0.2.0", ItemKind.Tool, ItemStage.NeedsLook, 6, 9, null, null,
                Note: "Helm không tự duyệt: workflow trên GitHub khác bản Anh đã xem lúc vẽ hình. Mở run để xem rồi tạo lô mới."),
            new("keyboard:stable", "Keyboard 0.1.4 → stable", ItemKind.Promote, ItemStage.Done, 4, 4, null, TimeSpan.Zero),
        ]),
        DeployDemoStage.Finished => new("Batch · 3 items", Now.AddMinutes(-26),
        [
            new("helm", "Helm v0.112.0", ItemKind.Helm, ItemStage.Done, 11, 11, null, TimeSpan.Zero),
            new("flow", "Flow 0.2.0", ItemKind.Tool, ItemStage.Done, 9, 9, null, TimeSpan.Zero),
            new("keyboard:stable", "Keyboard 0.1.4 → stable", ItemKind.Promote, ItemStage.Done, 4, 4, null, TimeSpan.Zero),
        ]),
        _ => new("Batch · 3 items", Now.AddMinutes(-7),
        [
            new("helm", "Helm v0.112.0", ItemKind.Helm, ItemStage.Building, 4, 11, "Build Android (arm64)", TimeSpan.FromMinutes(8),
                Usual: TimeSpan.FromMinutes(4), StepFor: TimeSpan.FromMinutes(2)),
            new("flow", "Flow 0.2.0", ItemKind.Tool, ItemStage.Waiting, 0, 9, null, TimeSpan.FromMinutes(3),
                Note: "Flow cần SDK 1.4: chạy sau khi Helm v0.112.0 phát hành xong."),
            new("keyboard:stable", "Keyboard 0.1.4 → stable", ItemKind.Promote, ItemStage.Done, 4, 4, null, TimeSpan.Zero),
        ]),
    };

    public static IReadOnlyList<Candidate> Candidates() =>
    [
        new("helm", "Helm", ItemKind.Helm, "0.111.0", "0.112.0",
        [
            "Deploy: thanh tiến độ nổi, phát hành theo lô",
            "Wallet: sửa số dư khi chuyển khoản giữa hai ví",
            "Notes: tìm cả trong tệp đính kèm",
            "Updates: hiện kích thước bản tải",
        ]),
        new("flow", "Flow", ItemKind.Tool, "0.1.0", "0.2.0", ["Nhánh gộp lại hiện đường nối", "Tìm trong mọi luồng"]),
        new("review", "Review", ItemKind.Tool, "0.1.1", "0.1.2", ["Mục đã lưu đồng bộ giữa các máy"]),
        new("keyboard:stable", "Keyboard", ItemKind.Promote, "0.1.4 preview", "0.1.4 stable", ["Đã chạy preview 2 ngày, không lỗi"], Stable: true),
    ];

    public static IReadOnlyList<PreCheck> Checks(bool problem = false) =>
    [
        new("On main", true, "main = develop = 7c41e2a"),
        new("CI green", !problem, problem ? "CI trên 7c41e2a đang đỏ: Helm.Ui.Tests (2 lỗi)." : "Build và test đều qua trên commit này."),
        new("Changelog", true, "CHANGELOG có mục 0.112.0."),
        new("Workflows", false, "release.yml đổi từ lần duyệt trước (2 dòng): sẽ hiện khi vẽ hình.", Blocking: false),
        new("Token", true, "Còn 61 ngày (hết hạn 10/02/2027)."),
    ];

    public static IReadOnlyList<HelmRelease> Releases() =>
    [
        new("0.111.0", Now.AddHours(-15), true, "Releases token, SDK 1.4, developer mode over MCP"),
        new("0.110.0", Now.AddDays(-2), false, "AI agent tới đúng bản tool sau khi cập nhật"),
        new("0.109.0", Now.AddDays(-2).AddHours(-5), false, "SDK 1.3: thư mục riêng, tệp lớn, cửa sổ riêng"),
        new("0.108.0", Now.AddDays(-2).AddHours(-9), false, "Gỡ tool package từ General → Tools"),
    ];

    public static IReadOnlyList<ToolVersions> Tools() =>
    [
        new("flow", "Flow", Voyage.ColourOf("flow"), null, "0.1.0", [], 7, "0.2.0"),
        new("review", "Review", Voyage.ColourOf("review"), "0.1.1", null, ["0.1.0"], 3, "0.1.2"),
        new("keyboard", "Keyboard", Voyage.ColourOf("keyboard"), "0.1.2", "0.1.4", ["0.1.1", "0.1.0"], 0, null),
        new("deploy", "Deploy", Voyage.ColourOf("deploy"), null, null, [], 12, "0.1.0"),
    ];

    public static IReadOnlyList<HistoryEntry> History() =>
    [
        new(Now.AddHours(-15), "Helm v0.111.0", true, "Duyệt trên web (lần cuối). Đã kiểm tra chữ ký bản Windows và 2 APK.", TimeSpan.FromMinutes(24)),
        new(Now.AddDays(-1).AddHours(-3), "Review 0.1.1 → stable", true, "Lên stable cùng Helm v0.110.0.", TimeSpan.FromMinutes(6)),
        new(Now.AddDays(-1).AddHours(-20), "Keyboard 0.1.3", false, "Huỷ: bị thay bằng 0.1.4 trong cùng ngày.", TimeSpan.FromMinutes(2)),
        new(Now.AddDays(-2), "Keyboard 0.1.4 · preview + stable", true, "Một lần build, một lần duyệt.", TimeSpan.FromMinutes(11)),
    ];

    public static DeployViewModel Page(DeployDemoStage stage) =>
        new(stage == DeployDemoStage.Next ? null : new BatchModel(Batch(stage)), Candidates(), Checks(), Releases(), Tools(), History());

    public static DeployOverlayModel Overlay(DeployDemoStage stage, bool collapsed = false) =>
        new(new BatchModel(Batch(stage))) { IsCollapsed = collapsed };
}
