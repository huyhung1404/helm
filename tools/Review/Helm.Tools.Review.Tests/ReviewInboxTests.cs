using System.Diagnostics;
using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Helm.Sdk;
using Helm.Sdk.Data;
using Helm.Sdk.Mcp;
using Helm.Sdk.Shell;

namespace Helm.Tools.Review.Tests;

/// <summary>The inbox: a folder in, an item out (pictures by path, links refused, rounds, answers), and the disk.</summary>
public sealed class ReviewInboxTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "helm-review-" + Guid.NewGuid().ToString("N"));
    private readonly DateTimeOffset _now = DateTimeOffset.Parse("2026-12-09T16:48:00+07:00");

    public ReviewInboxTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    private string InboxRoot => Path.Combine(_dir, "inbox");
    private ReviewDisk Disk => new(Path.Combine(_dir, "store"));
    // The test's files are all under the system's temp folder: only a "McpShots" folder counts as temporary here.
    private ReviewInbox Inbox(IReviewFileAccess? access = null) => new(InboxRoot, Disk, access ?? new PlainFileAccess(), () => _now,
        path => path.Split(Path.DirectorySeparatorChar).Contains("McpShots"));

    private string Item(string project, string name, string report, string? questions = null, bool ready = true)
    {
        var folder = Path.Combine(InboxRoot, project, name);
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "report.md"), report);
        if (questions is not null) File.WriteAllText(Path.Combine(folder, "questions.md"), questions);
        if (ready) File.WriteAllText(Path.Combine(folder, ".ready"), "");
        return folder;
    }

    private string Picture(string folder, string name)
    {
        Directory.CreateDirectory(folder);
        var file = Path.Combine(folder, name);
        File.WriteAllBytes(file, [0x89, 0x50, 0x4E, 0x47]);
        return file;
    }

    [Fact]
    public void Only_finished_folders_are_taken()
    {
        Item("QDC", "a", "x");
        Item("QDC", "b", "x", ready: false);
        Item("", "c", "x");
        Assert.Equal(["a", "c"], Inbox().ReadyFolders().Select(Path.GetFileName).Order());
    }

    [Fact]
    public void Pictures_named_by_path_come_in_moved_from_temp_and_copied_from_elsewhere()
    {
        var shots = Path.Combine(_dir, "QDC_Android", "Temp", "McpShots", "props");
        var tempShot = Picture(shots, "lv24_b_fridge.png");
        var sibling = Picture(shots, "lv20_b_fridge.png");
        var kept = Picture(Path.Combine(_dir, "Docs"), "design.png");
        var folder = Item("QDC_Android", "2026-12-09-1648-fridge", $"""
            ---
            title: "#1786 tủ lạnh"
            ---
            Lv24: Ảnh: {tempShot}

            Lv20: ảnh lv20_b_fridge.png cùng thư mục. Thiết kế: {kept}. Thiếu: C:\nowhere\x.png
            """, "## Commit?\n\n- Có\n- Không\n");

        var import = Inbox().Import(folder, _ => null);

        var item = Assert.IsType<ReviewItem>(import.Item);
        Assert.Equal("#1786 tủ lạnh", item.Title);
        Assert.Equal("QDC_Android", item.Project);
        Assert.Equal("QDC_Android/2026-12-09-1648-fridge", item.Source);
        Assert.Equal(["design.png", "lv20_b_fridge.png", "lv24_b_fridge.png"], item.Files.Select(f => f.Name));
        Assert.Single(item.Asks);
        Assert.Contains(import.Problems, p => p.Contains("x.png"));
        // Moved out of the temporary folder, copied from elsewhere, and nothing left in the inbox.
        Assert.False(File.Exists(tempShot));
        Assert.False(File.Exists(sibling));
        Assert.True(File.Exists(kept));
        Assert.False(Directory.Exists(folder));
        Assert.True(File.Exists(Path.Combine(Disk.FolderOf(item.Id), "lv24_b_fridge.png")));
        Assert.False(File.Exists(Path.Combine(Disk.FolderOf(item.Id), ".ready")));
    }

    [Fact]
    public void A_picture_the_user_may_not_read_stays_out()
    {
        var secret = Picture(Path.Combine(_dir, "other"), "secret.png");
        var folder = Item("P", "i", $"Ảnh: {secret}");
        var import = Inbox(new DenyAll()).Import(folder, _ => null);
        Assert.Empty(import.Item!.Files);
        Assert.Contains(import.Problems, p => p.Contains("Không được đọc"));
        Assert.True(File.Exists(secret));
    }

    [Fact]
    public void A_folder_with_a_junction_is_refused_and_left_alone()
    {
        if (!OperatingSystem.IsWindows()) return;
        var folder = Item("P", "i", "x");
        var outside = Path.Combine(_dir, "outside");
        Picture(outside, "a.png");
        Junction(Path.Combine(folder, "link"), outside);

        var import = Inbox().Import(folder, _ => null);

        Assert.True(import.Refused);
        Assert.True(File.Exists(Path.Combine(folder, ReviewInbox.Refused)));
        Assert.False(File.Exists(Path.Combine(folder, ".ready")));
        Assert.Empty(Inbox().ReadyFolders());
        Directory.Delete(Path.Combine(folder, "link"));
    }

    [Fact]
    public void Too_many_files_are_refused()
    {
        var folder = Item("P", "i", "x");
        for (var i = 0; i <= ReviewInbox.MaxFiles; i++) File.WriteAllText(Path.Combine(folder, $"f{i}.txt"), "x");
        Assert.True(Inbox().Import(folder, _ => null).Refused);
    }

    [Fact]
    public void The_same_folder_again_is_a_new_round_of_the_same_item()
    {
        var book = new ReviewBook(() => _now, Disk);
        var first = Inbox().Import(Item("P", "fix", "Lần 1", "## Commit?\n- Có\n- Không\n"), _ => null).Item!;
        book.Show(first);
        book.Answer(first.Id, "Không", "viền vẫn còn");

        var second = Inbox().Import(Item("P", "fix", "Lần 2: viền đã sạch", "## Commit?\n- Có\n- Không\n"), book.FromSource).Item!;
        book.Show(second);

        var item = book.Get(first.Id)!;
        Assert.Equal(first.Id, second.Id);
        Assert.Equal("Lần 2: viền đã sạch", item.Body);
        Assert.True(item.Waiting);
        Assert.Equal("Không — viền vẫn còn", Assert.Single(item.History).ToString());
    }

    [Fact]
    public void The_answer_goes_beside_the_folder_and_leaves_with_the_item()
    {
        var disk = Disk;
        var inbox = Inbox();
        var book = new ReviewBook(() => _now, disk);
        var item = inbox.Import(Item("QDC", "fix", "x", "## Commit rồi build?\n- Commit + build\n- Chỉ commit\n\n## Lv33 thử thế nào?\n"), _ => null).Item!;
        book.Show(item);
        book.Answer(item.Id, [new ReviewReply("Commit rồi build?", "Chỉ commit", "chưa build"), new ReviewReply("Lv33 thử thế nào?", null, "viết cheat")], "  nhớ chụp lại ảnh ");

        var file = inbox.WriteAnswer(book.Get(item.Id)!)!;
        Assert.Equal(Path.Combine(InboxRoot, "QDC", "fix.answer.md"), file);
        var text = File.ReadAllText(file);
        Assert.Contains("## Commit rồi build?\nChỉ commit — chưa build", text);
        Assert.Contains("## Lv33 thử thế nào?\nviết cheat", text);
        Assert.EndsWith("## Ghi chú thêm\nnhớ chụp lại ảnh\n", text);
        Assert.EndsWith("- Ghi chú thêm: nhớ chụp lại ảnh", ReviewPrompt.For(book.Get(item.Id)!));

        inbox.DeleteAnswer(item);
        Assert.False(File.Exists(file));
    }

    [Fact]
    public void Items_survive_a_restart()
    {
        var disk = Disk;
        var book = new ReviewBook(() => _now, disk);
        var item = Inbox().Import(Item("P", "a", "Báo cáo"), _ => null).Item!;
        book.Show(item);
        book.Save(item.Id);

        var again = disk.Load();
        var loaded = Assert.Single(again);
        Assert.True(loaded.Saved);
        Assert.Equal("Báo cáo", loaded.Body);
        Assert.Equal("P/a", loaded.Source);

        book.Delete(item.Id);
        Assert.Empty(disk.Load());
        Assert.False(Directory.Exists(disk.FolderOf(item.Id)));
    }

    [Fact]
    public void Documents_named_by_full_path_come_in_copied_as_tabs()
    {
        // An agent's own work files (a todo list in its scratchpad): copied, never taken away from it.
        var scratch = Path.Combine(_dir, "claude", "McpShots", "scratchpad");
        Directory.CreateDirectory(scratch);
        var tags = Path.Combine(scratch, "tags.txt");
        var todo = Path.Combine(scratch, "todo.txt");
        File.WriteAllText(tags, "TC_IAP_01: IAP");
        File.WriteAllText(todo, "1. TC_Race_01");
        var folder = Item("QDC", "cases", $"""
            Danh sách mã case theo từng loại và bảng gắn loại nằm ở:

            {tags}
            {todo}

            Không phải file: report.md, UIUnmaskCutout.mat, C:\nowhere\gone.txt
            """);

        var import = Inbox().Import(folder, _ => null);

        var item = import.Item!;
        Assert.Equal(["tags.txt", "todo.txt"], item.Files.Select(f => f.Name));
        Assert.All(item.Files, f => Assert.Equal(ReviewFileKind.Text, f.Kind));
        Assert.True(File.Exists(tags));
        Assert.True(File.Exists(todo));
        Assert.Equal(["Không thấy file C:\\nowhere\\gone.txt."], import.Problems);
        Assert.Equal("1. TC_Race_01", File.ReadAllText(Path.Combine(Disk.FolderOf(item.Id), "todo.txt")));

        // In the report the paths read as the files' names.
        var text = string.Concat(ReviewMarkdown.Parse(item.Body).OfType<MdParagraph>().SelectMany(p => p.Spans).Select(s => s.Text));
        Assert.Contains("tags.txt todo.txt", text);
        Assert.DoesNotContain(scratch, text);
    }

    [Fact]
    public void A_fetched_file_never_replaces_the_report()
    {
        var other = Path.Combine(_dir, "elsewhere", "report.md");
        Directory.CreateDirectory(Path.GetDirectoryName(other)!);
        File.WriteAllText(other, "another report");
        var item = Inbox().Import(Item("P", "i", $"Xem {other}"), _ => null).Item!;
        Assert.Equal("file-report.md", Assert.Single(item.Files).Name);
        Assert.Equal($"Xem {other}", item.Body);
    }

    [Fact]
    public void Temporary_folders_are_recognised()
    {
        Assert.True(ReviewInbox.IsTemporary(Path.Combine(Path.GetTempPath(), "a.png")));
        Assert.True(ReviewInbox.IsTemporary(@"C:\Project\QDC\QDC_Android\Temp\McpShots\x.png"));
        Assert.False(ReviewInbox.IsTemporary(@"C:\Project\QDC\Docs\x.png"));
    }

    internal static void Junction(string link, string target)
    {
        using var mklink = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{target}\"")
            { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true });
        mklink!.WaitForExit();
    }

    private sealed class DenyAll : IReviewFileAccess
    {
        public bool CanRead(string path) => false;
        public bool CanDelete(string path) => false;
    }
}

/// <summary>The running service: an inbox folder shows up in the page, and an agent waiting gets the answer.</summary>
public sealed class ReviewServiceTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "helm-review-svc-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    [AvaloniaFact]
    public async Task A_folder_in_the_inbox_opens_and_the_answer_reaches_a_waiting_agent()
    {
        var holder = new ReviewHolder();
        var navigation = new FakeNavigation();
        var service = new ReviewService(new FakeContext(), new FakeStorage(Path.Combine(_dir, "store")), navigation, new FakeWindows(), new FakeWeb(), holder,
            inboxRoot: new ReviewInboxRoot(Path.Combine(_dir, "inbox")));

        var folder = Path.Combine(_dir, "inbox", "QDC", "fix");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "report.md"), "---\ntitle: Fix\n---\nĐã sửa.");
        File.WriteAllText(Path.Combine(folder, "questions.md"), "## Commit?\n- Có\n- Không\n");
        File.WriteAllText(Path.Combine(folder, ".ready"), "");

        await service.ScanAsync();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.Equal("Fix", service.Model.Current?.Title);
        Assert.Equal([service.Model.Current!.Id], navigation.Shown);

        var wait = ReviewMcp.Tools(holder).Single(t => t.Name == "review_wait");
        var waiting = wait.Run(JsonDocument.Parse("""{"project":"QDC","item":"fix","timeout_s":30}""").RootElement, CancellationToken.None);
        Assert.False(waiting.IsCompleted);

        var item = service.Model.Current!;
        item.Questions[0].PickCommand.Execute(item.Questions[0].Choices[0]);
        item.SendCommand.Execute(null);

        using var result = JsonDocument.Parse(JsonSerializer.Serialize(await waiting));
        Assert.True(result.RootElement.GetProperty("answered").GetBoolean());
        Assert.Equal("Có", result.RootElement.GetProperty("replies")[0].GetProperty("choice").GetString());
        Assert.True(File.Exists(Path.Combine(_dir, "inbox", "QDC", "fix.answer.md")));

        var list = JsonSerializer.Serialize(await ReviewMcp.Tools(holder).Single(t => t.Name == "review_list").Run(JsonDocument.Parse("{}").RootElement, CancellationToken.None));
        Assert.Contains("QDC/fix", list);
    }

    [AvaloniaFact]
    public async Task A_developer_build_reads_the_real_inbox_too_and_answers_where_each_came_from()
    {
        var real = Path.Combine(_dir, "inbox");
        var dev = Path.Combine(_dir, "inbox-dev");
        var service = new ReviewService(new FakeContext(), new FakeStorage(Path.Combine(_dir, "store")), new FakeNavigation(), new FakeWindows(), new FakeWeb(),
            new ReviewHolder(), inboxRoot: new ReviewInboxRoot(real, dev));
        Assert.Equal(2, service.Inboxes.Count);

        void Drop(string root, string name)
        {
            var folder = Path.Combine(root, "QDC", name);
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "report.md"), $"---\ntitle: {name}\n---\nx");
            File.WriteAllText(Path.Combine(folder, "questions.md"), "## Ok?\n- Có\n- Không\n");
            File.WriteAllText(Path.Combine(folder, ".ready"), "");
        }
        Drop(real, "from-a-real-session");
        Drop(dev, "from-a-test");
        await service.ScanAsync();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();

        Assert.Equal(["from-a-real-session", "from-a-test"], service.Book.Items.Select(i => i.Title).Order());
        foreach (var title in new[] { "from-a-real-session", "from-a-test" })
        {
            service.Model.Open(service.Book.Items.Single(i => i.Title == title).Id);
            var item = service.Model.Current!;
            item.Questions[0].PickCommand.Execute(item.Questions[0].Choices[0]);
            item.SendCommand.Execute(null);
        }
        Assert.True(File.Exists(Path.Combine(real, "QDC", "from-a-real-session.answer.md")));
        Assert.True(File.Exists(Path.Combine(dev, "QDC", "from-a-test.answer.md")));
        Assert.False(File.Exists(Path.Combine(real, "QDC", "from-a-test.answer.md")));
    }

    private sealed class FakeContext : IToolContext
    {
        public ToolInfo Info { get; } = new ReviewTool().Info;
        public IToolData Data => throw new NotSupportedException();
        public IToolSettings Settings { get; } = new FakeSettings();
        public IToolMcp Mcp => throw new NotSupportedException();
        public IToolShell Shell { get; } = new FakeShell();
        public string Platform => "windows";
        public bool IsDevelopment => true;
        public string Version => "dev";
    }

    private sealed class FakeShell : IToolShell
    {
        public void Notify(string title, string message) { }
        public void Post(Action action) => Avalonia.Threading.Dispatcher.UIThread.Post(action);
        public void OpenTool(string id) { }
    }

    private sealed class FakeSettings : IToolSettings
    {
        public IToolSettingsStore<T> Get<T>(string name) where T : class, new() => new Store<T>();

        private sealed class Store<T> : IToolSettingsStore<T> where T : class, new()
        {
            public T Current { get; } = new();
            public void Update(Action<T> change) => change(Current);
            public event EventHandler<T>? Changed { add { } remove { } }
        }
    }

    private sealed class FakeStorage(string directory) : IToolStorage
    {
        public string Directory { get; } = System.IO.Directory.CreateDirectory(directory).FullName;
    }

    private sealed class FakeNavigation : IToolNavigation
    {
        public List<string> Shown { get; } = [];
        public void Show(string? argument = null) => Shown.Add(argument ?? "");
        public event Action<string>? Requested { add { } remove { } }
    }

    private sealed class FakeWindows : IToolWindows
    {
        public bool IsSupported => true;
        public void Open(string key, string title, Func<Control> content) { }
        public bool IsOpen(string key) => false;
        public void Close(string key) { }
        public event Action<string>? Closed { add { } remove { } }
    }

    private sealed class FakeWeb : IToolWebView
    {
        public bool IsSupported => false;
        public Control Create(ToolWebPage page) => throw new NotSupportedException();
    }
}
