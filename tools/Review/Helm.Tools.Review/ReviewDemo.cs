using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace Helm.Tools.Review;

public enum ReviewDemoStage
{
    /// <summary>A real-sized report Claude waits on: pictures inline, a question.</summary>
    Report,

    /// <summary>The same item on its pictures tab.</summary>
    Pictures,

    /// <summary>A picture open in the viewer.</summary>
    Viewer,

    /// <summary>A plan with an HTML page, shown again after a first answer.</summary>
    Page,

    /// <summary>A saved item, answered.</summary>
    Saved,

    /// <summary>Đóng on a temporary item: the question.</summary>
    Close,

    /// <summary>Claude's three questions open in their sheet.</summary>
    Questions,

    /// <summary>An answered item with its questions open: the answer and "Chép lại lời nhắn".</summary>
    Answered,

    /// <summary>Two items picked with Shift: Lưu / Đóng on both, in place of the storage line.</summary>
    Picked,

    /// <summary>The report alone in a window of its own.</summary>
    Window,

    /// <summary>Review's settings sheet.</summary>
    Settings,

    /// <summary>"Xoá khỏi mọi máy" on a saved item: the question.</summary>
    DeleteSaved,

    /// <summary>A saved item from another device, its files still on their way.</summary>
    Downloading,

    /// <summary>Lưu on an item over 50 MB: the question.</summary>
    SaveBig,

    Empty,
}

/// <summary>Items made up for the Gallery and the view's tests (no real data, pictures drawn in code).</summary>
public static class ReviewDemo
{
    public static ReviewViewModel Model(ReviewDemoStage stage)
    {
        var now = DateTimeOffset.Now;
        var book = new ReviewBook(() => now);
        var files = new DemoFiles();
        if (stage != ReviewDemoStage.Empty) Seed(book, files, now);
        var model = new ReviewViewModel(book, files, () => now);
        switch (stage)
        {
            case ReviewDemoStage.Page:
                model.Open("plan");
                break;
            case ReviewDemoStage.Saved or ReviewDemoStage.Answered:
                model.Open("wallet");
                break;
            case ReviewDemoStage.Picked:
                model.Check("log", range: true);
                break;
            case ReviewDemoStage.DeleteSaved:
                model.Open("wallet");
                break;
            case ReviewDemoStage.Downloading:
                // Saved on the home PC; here only its record has come so far (its files are not in DemoFiles).
                book.Put(new ReviewItem
                {
                    Id = "remote",
                    Title = "#1786 tủ lạnh, lần 3 (lưu ở PC nhà)",
                    Project = "QDC_Android",
                    ShownAt = now.AddHours(-1),
                    TouchedAt = now.AddHours(-1),
                    Saved = true,
                    Files = [new("lv24_b_fridge.png", 388_000), new("lv20_b_fridge.png", 401_000), new("todo.txt", 2_100)],
                    Body = "Lv24: tủ trên mép cao nhất của cụm băng. Ảnh: lv24_b_fridge.png\n\nLv20: đặt tủ trên quầy gỗ bên phải. Ảnh: lv20_b_fridge.png",
                });
                model.Open("remote");
                model.SetDownloading("remote", true);
                break;
            case ReviewDemoStage.SaveBig:
                book.Show(new ReviewItem
                {
                    Id = "big",
                    Title = "Quay màn hình Lv33: shipper đi qua tủ",
                    Project = "QDC_Android",
                    ShownAt = now.AddMinutes(-2),
                    Files = [new("lv33_shipper.mp4", 126_000_000), new("lv33_end.png", 512_000)],
                    Body = "Video cả lượt chơi Lv33, shipper đi qua chỗ tủ lạnh. Ảnh cuối lượt: lv33_end.png",
                });
                model.Open("big");
                break;
        }
        return model;
    }

    /// <summary>The page for <paramref name="stage"/>, with its tab or sheet open once it is on screen.</summary>
    public static Avalonia.Controls.Control View(ReviewDemoStage stage)
    {
        var model = Model(stage);
        if (stage == ReviewDemoStage.Window)
            return new ReviewWindowView(model, model.Model("fix")!);
        var view = new ReviewView(model);
        void Later(Action<ReviewItemView> action) => view.AttachedToVisualTree += (_, _) =>
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                if (view.ItemView is { } item) action(item);
            }, Avalonia.Threading.DispatcherPriority.Background);
        switch (stage)
        {
            case ReviewDemoStage.Pictures:
                Later(i => i.SelectTab("pictures"));
                break;
            case ReviewDemoStage.Viewer:
                Later(i => i.OpenPicture(1));
                break;
            case ReviewDemoStage.Page:
                Later(i => i.SelectTab("plan.html"));
                break;
            case ReviewDemoStage.Close:
                Later(i => i.RequestClose());
                break;
            case ReviewDemoStage.Questions or ReviewDemoStage.Answered:
                Later(i => i.OpenQuestions());
                break;
            case ReviewDemoStage.DeleteSaved:
                Later(i => i.AskDeleteSaved());
                break;
            case ReviewDemoStage.SaveBig:
                Later(i => i.AskSaveBig());
                break;
            case ReviewDemoStage.Settings:
                view.AttachedToVisualTree += (_, _) => Avalonia.Threading.Dispatcher.UIThread.Post(view.OpenSettings, Avalonia.Threading.DispatcherPriority.Background);
                break;
        }
        return view;
    }

    private static void Seed(ReviewBook book, DemoFiles files, DateTimeOffset now)
    {
        // A fix report Claude waits on (the shape of a real one).
        files.Add("fix", "3_step_play.png", Tutorial());
        files.Add("fix", "lv24_b_fridge.png", Fridge("Lv24", wood: false, ice: true, shiftRight: false));
        files.Add("fix", "lv20_b_fridge.png", Fridge("Lv20 · Family Sushi", wood: true, ice: true, shiftRight: true));
        files.Add("fix", "lv38_b_fridge.png", Fridge("Lv38 · Dave the Diver", wood: true, ice: false, shiftRight: true));
        // Read the way Helm reads an inbox folder: report.md + the files beside it.
        book.Show(ReviewFolder.Read("fix", "QDC_Android", now.AddMinutes(-6), FixReport, FixQuestions,
            [new("3_step_play.png", 412_000), new("lv24_b_fridge.png", 388_000), new("lv20_b_fridge.png", 401_000), new("lv38_b_fridge.png", 395_000)]));

        // A plan, shown again after "Sửa plan".
        files.Add("plan", "plan.html", null, "<html>…</html>");
        book.Show(new ReviewItem
        {
            Id = "plan",
            Title = "Plan: Review P0 (SDK 1.3)",
            Project = "Helm",
            ShownAt = now.AddHours(-2),
            Files = [new("plan.html", 48_000, "Plan P0, có sơ đồ các bước")],
            Body = "## Plan P0\n\nBốn thứ thêm vào `Helm.Sdk`, chỉ thêm, không sửa gì cũ:\n\n1. **Thư mục riêng** của tool, không đồng bộ.\n2. **Khung web** dùng chung (WebView2 / Android WebView).\n3. **Mở tool** có đưa Helm lên trước và chọn sẵn một bản.\n4. **Blob** cho dữ liệu đồng bộ của tool.\n\nChi tiết từng bước ở tab `plan.html`.",
            Asks = [new("Duyệt plan P0?", ["Duyệt", "Sửa plan"])],
        });
        book.Answer("plan", "Sửa plan", "gộp mở tool + chọn bản vào một lệnh");
        book.Show(book.Get("plan")! with
        {
            ShownAt = now.AddMinutes(-40),
            Answer = null,
            Body = "## Plan P0 (lần 2)\n\nĐã gộp **mở tool** và **chọn bản** vào một lệnh `OpenTool(id, select)`.\n\n1. **Thư mục riêng** của tool, không đồng bộ.\n2. **Khung web** dùng chung.\n3. `OpenTool(id, select, bringToFront)`.\n4. **Blob** cho dữ liệu đồng bộ của tool.",
        });

        // A log, no question.
        files.Add("log", "build.log", null, BuildLog);
        book.Show(new ReviewItem
        {
            Id = "log",
            Title = "Build 1.124.9 lỗi Gradle",
            Project = "QDC_Android",
            ShownAt = now.AddDays(-1).AddHours(-3),
            Files = [new("build.log", 96_000)],
            Body = "## Nguyên nhân\n\n`com.google.android.gms:play-services-ads` bị kéo hai bản (23.6 và 24.1). Dòng lỗi ở tab `build.log`.\n\n> Chưa sửa gì: chờ Anh xem log.",
        });

        // A saved one.
        files.Add("wallet", "before.png", Card("Trước", 3));
        files.Add("wallet", "after.png", Card("Sau", 2));
        book.Show(new ReviewItem
        {
            Id = "wallet",
            Title = "Wallet: tổng quan trước/sau",
            Project = "Helm",
            ShownAt = now.AddDays(-3),
            Files = [new("before.png", 210_000, "Trước"), new("after.png", 198_000, "Sau")],
            Body = "## Tổng quan Wallet\n\n![Trước](before.png)\n\n![Sau](after.png)\n\nGộp ba thẻ số dư thành một vòng; nợ chuyển xuống dưới.",
            Asks = [new("Giữ thiết kế mới?", ["Giữ", "Quay lại bản cũ"])],
        });
        book.Answer("wallet", "Giữ", null);
        book.Save("wallet");
    }

    /// <summary>
    /// A report.md as Claude writes it: front matter for the question, then the report as it would have gone to the chat,
    /// picture paths included (Helm draws them; nothing to mark up).
    /// </summary>
    private const string FixReport = """
        ---
        title: "#1730 viền nút Play · #1786 tủ lạnh"
        ---
        Em đã sửa #1730 và cả 3 trường hợp của #1786, kiểm tra trong Editor ở màn 19.5:9. Riêng phần tủ lạnh né shipper chưa test được bằng hình. Code chưa commit.

        ## #1730 – Viền nút Play trong tutorial

        Nguyên nhân thật: lỗ sáng được đục theo hình nút, nhưng đục luôn cả phần bóng mờ quanh nút, nên lộ ra một viền răng cưa màu nâu cam của nền popup. Lần sửa trước (copy kích thước nút) không có tác dụng vì lỗ sáng vốn đã tự khớp kích thước nút.

        Đã sửa: thêm shader HotPot/UI/UnmaskCutout và material UIUnmaskCutout.mat, chỉ đục theo phần đặc của nút. Em chỉ gắn vào tutorial prebooster; các tutorial khác giữ nguyên.

        Ảnh bước Play, viền đã sạch: C:\Project\QDC\QDC_Android\Temp\McpShots\prebooster_tut\3_step_play.png

        ## #1786 – Tủ lạnh

        Lv24 tủ chạm viền băng: em lấy mép trên của một mesh băng, trong khi viền ngoài là mesh khác cao hơn. Giờ lấy mép cao nhất của cả cụm băng, và bỏ bước hạ tủ xuống (bước này phán chạm băng không chính xác). Ảnh: C:\Project\QDC\QDC_Android\Temp\McpShots\props\lv24_b_fridge.png

        Family Sushi (Lv20): đặt tủ giống Dave the Diver, trên mặt quầy gỗ bên phải băng, dưới khách bên phải, không đè băng hay đũa. Ảnh: lv20_b_fridge.png cùng thư mục.

        Dave the Diver: vẫn đúng như trước, ảnh lv38_b_fridge.png.

        Lv33 né shipper: khi có shipper hoặc chef, nếu tủ chồng lên thân họ thì tủ dời sang phải cho qua hẳn. Nếu mép màn không đủ chỗ thì tủ co lại vừa khoảng còn lại. Phần này chưa test được bằng hình, vì probe chỉ giả lập được bộ đếm zoom chứ không gọi được shipper thật ra màn. Muốn chắc thì cần thử trong màn có shipper thật (Lv33).
        """;

    /// <summary>questions.md as Claude writes it: a "## " heading per question, what explains it, "- " choices.</summary>
    private const string FixQuestions = """
        ## Commit lên build_2026_w49 rồi build 1.125.x mới?

        Kèm shader HotPot/UI/UnmaskCutout, material UIUnmaskCutout.mat và 3 prefab (tủ lạnh Lv20, Lv24, Lv38). Sau đó em chuyển #1730 và #1786 sang fixing, như các lần trước.

        - Commit + build
        - Chỉ commit
        - Sửa lại

        ## OpenGameMode trong settings Editor đang là 2: Anh đổi, hay em trả về 0?

        Lúc trước em trả về 0, và các probe hôm nay đều lưu rồi trả lại giá trị lúc bắt đầu. Nếu không phải Anh đổi thì em trả về 0.

        - Anh đổi, giữ 2
        - Trả về 0

        ## Lv33 né shipper chưa test được bằng hình: thử thế nào?

        Probe chỉ giả lập được bộ đếm zoom, không gọi được shipper thật ra màn. Muốn chắc thì cần thử trong màn có shipper thật (Lv33): Anh chơi thử, hay em viết thêm cheat gọi shipper?
        """;

    private const string BuildLog = """
        > Task :launcher:checkReleaseDuplicateClasses FAILED
        FAILURE: Build failed with an exception.

        * What went wrong:
        Execution failed for task ':launcher:checkReleaseDuplicateClasses'.
        > Duplicate class com.google.android.gms.ads.AdRequest found in modules
            play-services-ads-lite-23.6.0-runtime (com.google.android.gms:play-services-ads-lite:23.6.0)
            play-services-ads-lite-24.1.0-runtime (com.google.android.gms:play-services-ads-lite:24.1.0)

        * Try:
        > Run with --stacktrace option to get the stack trace.

        BUILD FAILED in 2m 14s
        """;

    // ---- made-up pictures ----

    private sealed class DemoFiles : IReviewFiles
    {
        private readonly Dictionary<(string, string), Bitmap> _pictures = [];
        private readonly Dictionary<(string, string), string> _texts = [];

        public string Root { get; } = Path.Combine(Path.GetTempPath(), "helm-review-demo");

        public void Add(string item, string name, Bitmap? picture, string? text = null)
        {
            if (picture is not null) _pictures[(item, name)] = picture;
            if (text is not null) _texts[(item, name)] = text;
        }

        public string FolderOf(string itemId) => Path.Combine(Root, "items", itemId);
        public Bitmap? Picture(string itemId, string name) => _pictures.GetValueOrDefault((itemId, name));
        public string? Text(string itemId, string name) => _texts.GetValueOrDefault((itemId, name));
    }

    private const int W = 390, H = 845;
    private static readonly Typeface Face = new("Segoe UI", FontStyle.Normal, FontWeight.SemiBold);

    private static RenderTargetBitmap Draw(Action<DrawingContext> draw, int width = W, int height = H)
    {
        var bitmap = new RenderTargetBitmap(new PixelSize(width, height));
        using var context = bitmap.CreateDrawingContext();
        draw(context);
        return bitmap;
    }

    private static void Text(DrawingContext c, string text, double x, double y, double size, IBrush brush) =>
        c.DrawText(new FormattedText(text, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Face, size, brush), new Point(x, y));

    private static IBrush Fill(string hex, double opacity = 1) => new SolidColorBrush(Color.Parse(hex), opacity);

    private static void Kitchen(DrawingContext c)
    {
        c.DrawRectangle(new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
            GradientStops = { new GradientStop(Color.Parse("#F6C67A"), 0), new GradientStop(Color.Parse("#E8875A"), 1) },
        }, null, new Rect(0, 0, W, H));
        // Top bar: coins, level, timer
        c.DrawRectangle(Fill("#00000040"), null, new Rect(0, 0, W, 70));
        c.DrawRectangle(Fill("#FFD34D"), null, new Rect(16, 20, 92, 30), 15, 15);
        Text(c, "1 250", 36, 24, 16, Fill("#5A3A00"));
        c.DrawRectangle(Fill("#FFFFFF", 0.9), null, new Rect(150, 18, 90, 34), 17, 17);
        Text(c, "Lv 24", 172, 24, 17, Fill("#8A3B12"));
        // Customers
        for (var i = 0; i < 3; i++)
        {
            c.DrawEllipse(Fill("#FBE3C8"), null, new Point(80 + i * 115, 220), 34, 34);
            c.DrawRectangle(Fill(i == 1 ? "#4C7DD8" : "#D85A4C"), null, new Rect(48 + i * 115, 256, 64, 90), 14, 14);
        }
    }

    private static Bitmap Tutorial() => Draw(c =>
    {
        Kitchen(c);
        // The dimmed screen with a clean hole over Play.
        var hole = new Rect(115, 600, 160, 64);
        var dim = new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(new Rect(0, 0, W, H)), new RectangleGeometry(hole.Inflate(4), 36, 36));
        c.DrawGeometry(Fill("#000000", 0.62), null, dim);
        c.DrawRectangle(Fill("#3FBF5A"), new Pen(Fill("#2C8F42"), 3), hole, 32, 32);
        Text(c, "PLAY", 165, 614, 26, Brushes.White);
        c.DrawRectangle(Fill("#FFFFFF"), null, new Rect(70, 470, 250, 78), 18, 18);
        Text(c, "Nhấn Play để bắt đầu!", 94, 495, 18, Fill("#3A2A1A"));
        // The hand
        c.DrawEllipse(Fill("#FFE0C2"), new Pen(Fill("#8A5A3A"), 2), new Point(250, 700), 22, 22);
        c.DrawRectangle(Fill("#FFE0C2"), new Pen(Fill("#8A5A3A"), 2), new Rect(240, 700, 22, 60), 8, 8);
    });

    private static Bitmap Fridge(string label, bool wood, bool ice, bool shiftRight) => Draw(c =>
    {
        Kitchen(c);
        // Counter
        c.DrawRectangle(Fill(wood ? "#A0663A" : "#7A7F8C"), null, new Rect(0, 470, W, 375));
        c.DrawRectangle(Fill(wood ? "#C4874F" : "#9AA0AD"), null, new Rect(0, 460, W, 24));
        if (ice)
        {
            // The ice: two meshes, the outer rim higher
            c.DrawRectangle(Fill("#BFE9FF"), new Pen(Fill("#FFFFFF"), 2), new Rect(40, 500, 220, 120), 10, 10);
            c.DrawRectangle(Fill("#E4F7FF"), null, new Rect(30, 486, 240, 22), 8, 8);
        }
        var x = shiftRight ? 280 : 150;
        var y = ice ? 400 : 380;
        c.DrawRectangle(Fill("#F4F7FA"), new Pen(Fill("#9AA6B2"), 2), new Rect(x, y, 88, 84), 10, 10);
        c.DrawRectangle(Fill("#D7DEE6"), null, new Rect(x + 8, y + 10, 72, 30), 4, 4);
        c.DrawRectangle(Fill("#9AA6B2"), null, new Rect(x + 70, y + 50, 6, 22), 3, 3);
        // A guide where the fridge sits
        c.DrawLine(new Pen(Fill("#22C55E"), 2, dashStyle: DashStyle.Dash), new Point(0, y + 84), new Point(W, y + 84));
        c.DrawRectangle(Fill("#000000", 0.55), null, new Rect(12, 790, W - 24, 40), 10, 10);
        Text(c, label, 24, 799, 16, Brushes.White);
    });

    private static Bitmap Card(string label, int rings) => Draw(c =>
    {
        c.DrawRectangle(Fill("#15171C"), null, new Rect(0, 0, 640, 420));
        c.DrawEllipse(Fill("#0077F2", 0.25), null, new Point(60, 40), 170, 120);
        c.DrawEllipse(Fill("#00CFC0", 0.18), null, new Point(600, 400), 180, 120);
        Text(c, label.ToUpperInvariant(), 28, 22, 14, Fill("#00C6E0"));
        for (var i = 0; i < rings; i++)
        {
            var box = new Rect(28 + i * 200, 70, 180, 170);
            c.DrawRectangle(Fill("#FFFFFF", 0.06), new Pen(Fill("#FFFFFF", 0.12), 1), box, 12, 12);
            c.DrawEllipse(null, new Pen(Fill(i == 0 ? "#06AEFF" : "#00CFC0"), 10), box.Center, 52, 52);
        }
        for (var i = 0; i < 3; i++)
            c.DrawRectangle(Fill("#FFFFFF", 0.06), null, new Rect(28, 270 + i * 46, 584, 36), 10, 10);
    }, 640, 420);
}
