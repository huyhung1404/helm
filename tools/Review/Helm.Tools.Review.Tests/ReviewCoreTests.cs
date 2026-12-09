namespace Helm.Tools.Review.Tests;

public sealed class ReviewCoreTests
{
    [Fact]
    public void Markdown_reads_a_report()
    {
        var blocks = ReviewMarkdown.Parse("""
            ## #1730 – Viền nút Play

            **Nguyên nhân thật:** lỗ sáng đục cả `bóng mờ`
            quanh nút.

            ![Bước Play](3_step_play.png)

            - Lv24: mép cao nhất
              của cụm băng
            - Lv20 *chưa test*

            1. Commit
            2. Build

            ```
            BUILD FAILED
            ```
            > Chờ Anh xem.
            """);

        Assert.Collection(blocks,
            b => Assert.Equal(2, Assert.IsType<MdHeading>(b).Level),
            b =>
            {
                var spans = Assert.IsType<MdParagraph>(b).Spans;
                Assert.Equal(new MdSpan("Nguyên nhân thật:", MdStyle.Bold), spans[0]);
                Assert.Contains(new MdSpan("bóng mờ", MdStyle.Code), spans);
                Assert.EndsWith("quanh nút.", spans[^1].Text);
            },
            b => Assert.Equal(new MdPicture("3_step_play.png", "Bước Play"), b),
            b =>
            {
                var list = Assert.IsType<MdList>(b);
                Assert.False(list.Ordered);
                Assert.Equal(2, list.Items.Count);
                Assert.Contains("của cụm băng", string.Concat(list.Items[0].Select(s => s.Text)));
                Assert.Contains(new MdSpan("chưa test", MdStyle.Italic), list.Items[1]);
            },
            b => Assert.True(Assert.IsType<MdList>(b).Ordered),
            b => Assert.Equal("BUILD FAILED", Assert.IsType<MdCode>(b).Text),
            b => Assert.IsType<MdQuote>(b));
    }

    [Fact]
    public void File_names_with_underscores_stay_plain()
    {
        var spans = ReviewMarkdown.Spans("Ảnh: lv24_b_fridge.png và lv20_b_fridge.png");
        Assert.Equal([new MdSpan("Ảnh: lv24_b_fridge.png và lv20_b_fridge.png")], spans);
    }

    [Fact]
    public void Showing_again_keeps_the_earlier_answer()
    {
        var now = DateTimeOffset.Parse("2026-12-09T10:00:00+07:00");
        var book = new ReviewBook(() => now);
        var item = new ReviewItem { Id = "a", Title = "Plan", ShownAt = now, Asks = [new("Duyệt?", ["Duyệt", "Sửa"])] };
        book.Show(item);
        Assert.True(book.Get("a")!.Waiting);

        book.Answer("a", "Sửa", "  gộp hai bước ");
        Assert.Equal("gộp hai bước", book.Get("a")!.Answer!.Replies[0].Note);

        book.Show(item with { Body = "lần 2" });
        var shown = book.Get("a")!;
        Assert.True(shown.Waiting);
        Assert.Equal("Sửa — gộp hai bước", Assert.Single(shown.History).ToString());
    }

    [Fact]
    public void Sweep_deletes_only_untouched_temporary_items()
    {
        var now = DateTimeOffset.Parse("2026-12-09T10:00:00+07:00");
        var book = new ReviewBook(() => now);
        book.Show(new ReviewItem { Id = "old", Title = "old", ShownAt = now.AddDays(-8) });
        book.Show(new ReviewItem { Id = "kept", Title = "kept", ShownAt = now.AddDays(-8) });
        book.Save("kept");
        book.Show(new ReviewItem { Id = "opened", Title = "opened", ShownAt = now.AddDays(-8) });
        book.Touch("opened");
        book.Show(new ReviewItem { Id = "new", Title = "new", ShownAt = now.AddDays(-2) });

        Assert.Equal(1, book.Sweep());
        Assert.Equal(["kept", "new", "opened"], book.Items.Select(i => i.Id).Order());
        Assert.Null(book.Get("old"));
    }
}

public sealed class ReviewFolderTests
{
    [Fact]
    public void Picture_paths_in_the_text_become_pictures_after_their_paragraph()
    {
        var blocks = ReviewMarkdown.Parse("""
            Ảnh bước Play: C:\Project\QDC\Temp\McpShots\prebooster_tut\3_step_play.png

            Lv20: ảnh lv20_b_fridge.png cùng thư mục, còn 19.5:9 và UIUnmaskCutout.mat thì không phải ảnh.

            Lại nhắc 3_step_play.png: không vẽ lần hai.
            """);

        Assert.Collection(blocks,
            b => Assert.Equal("Ảnh bước Play: 3_step_play.png", string.Concat(Assert.IsType<MdParagraph>(b).Spans.Select(s => s.Text))),
            b => Assert.Equal("3_step_play.png", Assert.IsType<MdPicture>(b).File),
            b => Assert.IsType<MdParagraph>(b),
            b => Assert.Equal("lv20_b_fridge.png", Assert.IsType<MdPicture>(b).File),
            b => Assert.IsType<MdParagraph>(b));
    }

    [Fact]
    public void A_folder_reads_into_an_item()
    {
        var item = ReviewFolder.Read("a", "QDC_Android", DateTimeOffset.Now, """
            ---
            title: "#1730 viền nút Play"
            ---
            Đã sửa.
            """, """
            ## Commit lên build_2026_w49 rồi build 1.125.x mới?

            Kèm shader và 3 prefab.
            Sau đó chuyển sang fixing.

            - Commit + build
            - Chỉ commit

            ## Lv33 thử thế nào?
            """, [new("report.md", 10), new("questions.md", 10), new(".ready", 0), new("a.png", 100), new("build.log", 50)]);

        Assert.Equal("#1730 viền nút Play", item.Title);
        Assert.Equal("Đã sửa.", item.Body);
        Assert.Collection(item.Asks,
            a =>
            {
                Assert.Equal("Commit lên build_2026_w49 rồi build 1.125.x mới?", a.Text);
                Assert.Equal("Kèm shader và 3 prefab.\nSau đó chuyển sang fixing.", a.Detail);
                Assert.Equal(["Commit + build", "Chỉ commit"], a.Choices);
            },
            a =>
            {
                Assert.Equal("Lv33 thử thế nào?", a.Text);
                Assert.Empty(a.Choices);
                Assert.Null(a.Detail);
            });
        Assert.Equal(["a.png", "build.log"], item.Files.Select(f => f.Name));
    }

    [Fact]
    public void Without_front_matter_the_first_line_is_the_title()
    {
        var item = ReviewFolder.Read("a", null, DateTimeOffset.Now, "## Build lỗi Gradle\n\nChi tiết.", null, []);
        Assert.Equal("Build lỗi Gradle", item.Title);
        Assert.Empty(item.Asks);
    }
}
