using System.Collections.ObjectModel;
using System.Globalization;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Helm.Tools.Review;

/// <summary>Where an item's files are: pictures and text read from its folder (made up in the Gallery).</summary>
public interface IReviewFiles
{
    /// <summary>The storage folder ("Mở thư mục").</summary>
    string Root { get; }

    string FolderOf(string itemId);

    Bitmap? Picture(string itemId, string name);

    string? Text(string itemId, string name);
}

/// <summary>
/// Review's page: one tab per project (the repo a Claude session ran in), its items (waiting first), the open one with
/// its tabs, Claude's question and the answer.
/// </summary>
public sealed partial class ReviewViewModel : ObservableObject
{
    private static readonly CultureInfo Vi = CultureInfo.GetCultureInfo("vi-VN");
    private readonly ReviewBook _book;
    private readonly Func<DateTimeOffset> _now;

    public ReviewViewModel(ReviewBook book, IReviewFiles files, Func<DateTimeOffset> now)
    {
        _book = book;
        Files = files;
        _now = now;
        book.Changed += Refresh;
        Refresh();
        OpenFirst();
    }

    /// <summary>The tab of items sent from no project.</summary>
    public const string NoProject = "Khác";

    public static string ProjectOf(ReviewItem item) => item.Project ?? NoProject;

    public IReviewFiles Files { get; }

    public ObservableCollection<ItemCard> Temp { get; } = [];
    public ObservableCollection<ItemCard> Saved { get; } = [];

    /// <summary>One per project that has items, the latest first.</summary>
    public ObservableCollection<ProjectTab> Projects { get; } = [];

    /// <summary>The project whose items are listed.</summary>
    [ObservableProperty] private string? _project;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasOpen))] private ItemModel? _current;
    [ObservableProperty] private string _countsLine = "";
    [ObservableProperty] private string _storageLine = "";
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasNoItems))] private bool _hasItems;
    [ObservableProperty] private bool _hasSaved;

    /// <summary>Đóng on a temporary item asks first (off: "Không hỏi lại").</summary>
    [ObservableProperty] private bool _askBeforeClose = true;

    /// <summary>Where a new item opens: the Review tab, or a window of its own with only the report.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(OpensInWindow))] private ReviewOpenIn _openIn = ReviewOpenIn.Tab;

    /// <summary>This device can open windows of a tool's own (a PC): the "Cửa sổ riêng" option and ⧉ show.</summary>
    public bool WindowsSupported { get; init; } = true;

    /// <summary>Makes the web view for an HTML file (folder, file); null: the tab offers the browser instead.</summary>
    public Func<string, string, Avalonia.Controls.Control?>? WebPage { get; init; }

    /// <summary>Hùng sent his answer to an item (the id): it goes back to the agent.</summary>
    public event Action<string>? Answered;

    /// <summary>The report's and the questions' text size (Cài đặt → Cỡ chữ).</summary>
    [ObservableProperty] private double _textSize = 14.5;

    /// <summary>The sizes offered, with their names.</summary>
    public static IReadOnlyList<(string Label, double Size)> TextSizes { get; } =
        [("Nhỏ", 13), ("Vừa", 14.5), ("Lớn", 16.5), ("Rất lớn", 19)];

    partial void OnTextSizeChanged(double value) => Changed?.Invoke();

    public bool OpensInWindow
    {
        get => OpenIn == ReviewOpenIn.Window;
        set => OpenIn = value ? ReviewOpenIn.Window : ReviewOpenIn.Tab;
    }

    public bool HasNoItems => !HasItems;
    public bool HasOpen => Current is not null;

    /// <summary>An item to show in a window of its own (a new item while <see cref="OpenIn"/> is Window, or ⧉).</summary>
    public event Action<ItemModel>? WindowRequested;

    /// <summary>An item to show in the Review tab (from its window: "Mở trong tab Review"; or a new one).</summary>
    public event Action<string>? TabRequested;

    /// <summary>An item was closed or deleted: a window showing it closes.</summary>
    public event Action<string>? ItemClosed;

    /// <summary>A folder to show in Explorer.</summary>
    public event Action<string>? FolderRequested;

    public void Open(string id)
    {
        if (_book.Get(id) is not { } item) return;
        _book.Touch(id);
        if (ProjectOf(item) != Project)
        {
            // A new item (or one opened from elsewhere) brings its project's tab with it.
            Project = ProjectOf(item);
            Refresh();
        }
        foreach (var card in Temp.Concat(Saved)) card.IsSelected = card.Id == id;
        Current = new ItemModel(item, this);
        Opened?.Invoke(id);
    }

    /// <summary>An item was opened (a saved item from another device fetches its files then).</summary>
    public event Action<string>? Opened;

    /// <summary>Lưu on an item bigger than this asks first (it is uploaded and counts against the sync quota).</summary>
    public const long SaveAskAbove = 50L * 1024 * 1024;

    private readonly HashSet<string> _downloading = [];

    /// <summary>The files of a saved item from another device are being fetched (true) or have arrived (false).</summary>
    public void SetDownloading(string id, bool on)
    {
        if (on ? _downloading.Add(id) : _downloading.Remove(id))
            if (Current is { } open && open.Id == id) Current = new ItemModel(open.Item, this, open.Tab);
    }

    internal bool IsDownloading(string id) => _downloading.Contains(id);

    /// <summary>A new item came in (the inbox): it opens where Hùng chose, in front.</summary>
    public void Arrived(string id)
    {
        if (OpenIn == ReviewOpenIn.Window && WindowsSupported && _book.Get(id) is { } item) WindowRequested?.Invoke(new ItemModel(item, this));
        else
        {
            Open(id);
            TabRequested?.Invoke(id);
        }
    }

    /// <summary>A model of an item for a window of its own.</summary>
    public ItemModel? Model(string id) => _book.Get(id) is { } item ? new ItemModel(item, this) : null;

    internal void PopOut(ItemModel item) => WindowRequested?.Invoke(new ItemModel(item.Item, this));

    internal void ShowInTab(ItemModel item)
    {
        Open(item.Id);
        TabRequested?.Invoke(item.Id);
    }

    /// <summary>Switches to a project's tab and opens its first item.</summary>
    public void SelectProject(string project)
    {
        if (project == Project) return;
        Project = project;
        Current = null;
        Refresh();
        OpenFirst();
    }

    private void OpenFirst()
    {
        if ((Temp.FirstOrDefault() ?? Saved.FirstOrDefault()) is { } first) Open(first.Id);
    }

    internal void Save(string id) => _book.Save(id);

    /// <summary>Đóng: a saved item just closes; a temporary one is deleted (after the item's view asked, unless told not to).</summary>
    internal void Close(ItemModel item, Action ask)
    {
        if (item.IsSaved) Dismiss(item.Id);
        else if (AskBeforeClose) ask();
        else Delete(item.Id);
    }

    public void Delete(string id)
    {
        Dismiss(id);
        _book.Delete(id);
    }

    /// <summary>"Lưu" in the close question: keeps it, and closes it.</summary>
    public void SaveAndClose(string id)
    {
        _book.Save(id);
        Dismiss(id);
    }

    private void Dismiss(string id)
    {
        if (Current?.Id == id) Current = null;
        foreach (var card in Temp.Concat(Saved)) card.IsSelected = false;
        ItemClosed?.Invoke(id);
    }

    [RelayCommand]
    private void OpenStorage() => FolderRequested?.Invoke(Files.Root);

    internal void OpenItemFolder(string id) => FolderRequested?.Invoke(Files.FolderOf(id));

    internal void Answer(string id, IReadOnlyList<ReviewReply> replies, string? note = null)
    {
        _book.Answer(id, replies, note);
        Answered?.Invoke(id);
    }

    /// <summary>The message to paste into the waiting Claude session for the item's answer (null: not answered).</summary>
    public string? PromptFor(string id) => _book.Get(id) is { } item ? ReviewPrompt.For(item) : null;

    /// <summary>
    /// Whether an agent is waiting for an item's answer right now (review_wait on its inbox folder): the answer then
    /// reaches it by itself, so nothing is copied and nothing is said. Set by the service.
    /// </summary>
    public Func<ReviewItem, bool>? IsAwaited { get; set; }

    /// <summary>A short message for Hùng at the bottom of the page ("copied"); the views show it for a moment.</summary>
    public event Action<string>? NoticeRequested;

    internal void Notice(string text) => NoticeRequested?.Invoke(text);

    // ---- several items at once (Shift: a range, Ctrl: one more) ----

    private readonly HashSet<string> _checked = [];
    private string? _anchor;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasChecked), nameof(CheckedLine))] private int _checkedCount;

    public bool HasChecked => CheckedCount > 0;
    public string CheckedLine => $"Đã chọn {CheckedCount} bản · Esc để bỏ chọn";

    /// <summary>The chosen items' ids, in the list's order.</summary>
    public IReadOnlyList<string> CheckedIds => Temp.Concat(Saved).Select(c => c.Id).Where(_checked.Contains).ToList();

    /// <summary>
    /// Shift+click (<paramref name="range"/>): every item from the last one picked (or the open one) to this one;
    /// Ctrl+click: this one in or out.
    /// </summary>
    public void Check(string id, bool range)
    {
        var order = Temp.Concat(Saved).Select(c => c.Id).ToList();
        var anchor = _anchor ?? Current?.Id;
        var to = order.IndexOf(id);
        var from = anchor is null ? -1 : order.IndexOf(anchor);
        if (range && from >= 0 && to >= 0)
            foreach (var each in order.Skip(Math.Min(from, to)).Take(Math.Abs(from - to) + 1)) _checked.Add(each);
        else if (!_checked.Remove(id)) _checked.Add(id);
        _anchor = id;
        ApplyChecked();
    }

    [RelayCommand]
    public void ClearChecked()
    {
        _checked.Clear();
        _anchor = null;
        ApplyChecked();
    }

    private void ApplyChecked()
    {
        _checked.IntersectWith(_book.Items.Select(i => i.Id));
        foreach (var card in Temp.Concat(Saved)) card.IsChecked = _checked.Contains(card.Id);
        CheckedCount = _checked.Count;
    }

    /// <summary>How many of the chosen items are temporary (closing those deletes them).</summary>
    public int CheckedTemp => _checked.Count(id => _book.Get(id) is { Saved: false });

    /// <summary>Lưu on the chosen ones: each temporary one is kept.</summary>
    [RelayCommand]
    public void SaveChecked()
    {
        foreach (var id in CheckedIds) _book.Save(id);
        ClearChecked();
    }

    /// <summary>Đóng on the chosen ones: the temporary ones are deleted, the saved ones just close.</summary>
    public void CloseChecked()
    {
        foreach (var id in CheckedIds)
        {
            if (_book.Get(id) is { Saved: true }) Dismiss(id);
            else Delete(id);
        }
        ClearChecked();
    }

    private void Refresh()
    {
        var all = _book.Items;
        var projects = all.GroupBy(ProjectOf).OrderByDescending(g => g.Max(i => i.ShownAt))
            .Select(g => new ProjectTab(g.Key, g.Count(i => i.Waiting), g.Count())).ToList();
        if (Project is null || projects.All(p => p.Name != Project)) Project = projects.FirstOrDefault()?.Name;
        if (!projects.SequenceEqual(Projects))
        {
            Projects.Clear();
            foreach (var tab in projects) Projects.Add(tab);
        }
        var items = all.Where(i => ProjectOf(i) == Project).ToList();
        Sync(Temp, items.Where(i => !i.Saved).OrderByDescending(i => i.Waiting).ThenByDescending(i => i.ShownAt));
        Sync(Saved, items.Where(i => i.Saved));
        HasItems = all.Count > 0;
        HasSaved = Saved.Count > 0;
        var waiting = items.Count(i => i.Waiting);
        CountsLine = items.Count == 0 ? "" : string.Join(" · ", new[]
        {
            waiting > 0 ? $"{waiting} chờ Anh trả lời" : null,
            Temp.Count > 0 ? $"{Temp.Count} tạm" : null,
            Saved.Count > 0 ? $"{Saved.Count} đã lưu" : null,
        }.Where(s => s is not null));
        StorageLine = $"Tạm {Size(all.Where(i => !i.Saved).Sum(i => i.Size))} · Đã lưu {Size(all.Where(i => i.Saved).Sum(i => i.Size))}";
        if (Current is { } open)
            Current = _book.Get(open.Id) is { } fresh ? new ItemModel(fresh, this, open.Tab) : null;
        // Picked items that went away (deleted, swept) are no longer picked.
        _checked.IntersectWith(all.Select(i => i.Id));
        CheckedCount = _checked.Count;
        Changed?.Invoke();
    }

    /// <summary>The items changed (an answer, a save, a new showing): a window showing one reloads it.</summary>
    public event Action? Changed;

    private void Sync(ObservableCollection<ItemCard> target, IEnumerable<ReviewItem> items)
    {
        target.Clear();
        foreach (var item in items)
            target.Add(new ItemCard(item, Meta(item, withProject: false)) { IsSelected = item.Id == Current?.Id, IsChecked = _checked.Contains(item.Id) });
    }

    internal string Meta(ReviewItem item, bool withProject = true)
    {
        var parts = new List<string>();
        if (withProject && item.Project is { } project) parts.Add(project);
        parts.Add(When(item.ShownAt));
        var pictures = item.Files.Count(f => f.Kind == ReviewFileKind.Picture);
        if (pictures > 0) parts.Add($"{pictures} ảnh");
        var pages = item.Files.Count(f => f.Kind == ReviewFileKind.Html);
        if (pages > 0) parts.Add($"{pages} trang");
        return string.Join(" · ", parts);
    }

    internal string When(DateTimeOffset at)
    {
        var now = _now();
        if (at.Date == now.Date) return at.ToString("HH:mm", Vi);
        if (at.Date == now.Date.AddDays(-1)) return "hôm qua " + at.ToString("HH:mm", Vi);
        return at.ToString("dd/MM HH:mm", Vi);
    }

    internal string Expiry(ReviewItem item)
    {
        var left = item.TouchedAt + ReviewBook.SweepAfter - _now();
        var days = Math.Max(1, (int)Math.Ceiling(left.TotalDays));
        return $"tự xoá sau {days} ngày nếu không mở lại";
    }

    public static string Size(long bytes) => bytes switch
    {
        < 1024 => $"{bytes} B",
        < 1024 * 1024 => (bytes / 1024.0).ToString("0", Vi) + " KB",
        _ => (bytes / 1024.0 / 1024).ToString("0.#", Vi) + " MB",
    };
}

/// <summary>Where a new item opens.</summary>
public enum ReviewOpenIn
{
    Tab,
    Window,
}

/// <summary>A project's tab: its name, and how many of its items Claude waits on.</summary>
public sealed record ProjectTab(string Name, int Waiting, int Count)
{
    public string Label => Waiting > 0 ? $"{Name} · {Waiting}" : Name;
}

/// <summary>An item in the list.</summary>
public sealed partial class ItemCard(ReviewItem item, string meta) : ObservableObject
{
    public string Id { get; } = item.Id;
    public string Title { get; } = item.Title;
    public string Meta { get; } = meta;
    public bool IsWaiting { get; } = item.Waiting;
    /// <summary>What it mostly holds: pictures, a page, a text file, or only a report.</summary>
    public FluentIcons.Common.Symbol Icon { get; } = item.Files.FirstOrDefault()?.Kind switch
    {
        ReviewFileKind.Picture => FluentIcons.Common.Symbol.Image,
        ReviewFileKind.Html => FluentIcons.Common.Symbol.Globe,
        ReviewFileKind.Text => FluentIcons.Common.Symbol.DocumentText,
        _ => FluentIcons.Common.Symbol.TextDescription,
    };

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsLit))] private bool _isSelected;

    /// <summary>Picked with Shift or Ctrl, for Lưu / Đóng on several at once.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsLit), nameof(IsPlain))] private bool _isChecked;

    /// <summary>The card shows the strong stroke: the open one, or a picked one.</summary>
    public bool IsLit => IsSelected || IsChecked;

    /// <summary>Its kind icon (a picked card shows a tick instead).</summary>
    public bool IsPlain => !IsChecked;
}

public enum ReviewTabKind
{
    Report,
    Pictures,
    Html,
    Text,
}

/// <summary>A tab of the open item: the report, all pictures, or one page / text file.</summary>
public sealed record ReviewTab(string Key, string Label, ReviewTabKind Kind, ReviewFile? File = null);

/// <summary>A picture of the open item.</summary>
public sealed record PictureModel(int Index, string Name, string? Caption, Bitmap? Picture, string Size)
{
    public string Label => Caption ?? Name;
}

/// <summary>One of Claude's choices.</summary>
public sealed partial class ChoiceModel(string text, bool isOther = false) : ObservableObject
{
    public string Text { get; } = text;

    /// <summary>"Khác": Hùng types his own answer.</summary>
    public bool IsOther { get; } = isOther;
    [ObservableProperty] private bool _isSelected;
}

/// <summary>One of Claude's questions in the sheet: the question, its explanation, its choices, a note.</summary>
public sealed partial class QuestionModel : ObservableObject
{
    private readonly Action _changed;

    public QuestionModel(int index, int count, ReviewAsk ask, ReviewReply? answered, Action changed)
    {
        _changed = changed;
        Ask = ask;
        Number = count > 1 ? $"CÂU {index + 1} / {count}" : "CLAUDE HỎI";
        // A question with choices always has "Khác": picking it opens a box for an answer of Hùng's own.
        var choices = ask.Choices.Select(c => new ChoiceModel(c, IsOtherText(c))).ToList();
        if (choices.Count > 0 && !choices.Any(c => c.IsOther)) choices.Add(new ChoiceModel(OtherText, isOther: true));
        Choices = choices;
        Answered = answered?.ToString() ?? "";
    }

    public ReviewAsk Ask { get; }
    public string Number { get; }
    public string Text => Ask.Text;
    public string? Detail => Ask.Detail;
    public bool HasDetail => !string.IsNullOrWhiteSpace(Ask.Detail);
    public IReadOnlyList<ChoiceModel> Choices { get; }
    public bool HasChoices => Choices.Count > 0;

    /// <summary>The reply already sent (answered items).</summary>
    public string Answered { get; }

    public bool IsAnswered => Answered.Length > 0;

    [ObservableProperty] private ChoiceModel? _choice;
    [ObservableProperty] private string _note = "";

    public const string OtherText = "Khác";

    private static bool IsOtherText(string text) =>
        text.Trim().TrimEnd('.', '…', ':').Trim().Equals(OtherText, StringComparison.OrdinalIgnoreCase);

    public string NoteHint => HasChoices ? "Nhập câu trả lời khác" : "Trả lời Claude";

    /// <summary>The text box: always for a question without choices; with choices only once "Khác" is picked.</summary>
    public bool ShowNote => !HasChoices || Choice?.IsOther == true;

    /// <summary>A question with choices needs one ("Khác" needs words too); a question without needs words.</summary>
    public bool IsReady => HasChoices
        ? Choice is not null && (!Choice.IsOther || Note.Trim().Length > 0)
        : Note.Trim().Length > 0;

    partial void OnChoiceChanged(ChoiceModel? value)
    {
        OnPropertyChanged(nameof(ShowNote));
        _changed();
    }
    partial void OnNoteChanged(string value) => _changed();

    [RelayCommand]
    private void Pick(ChoiceModel choice)
    {
        foreach (var c in Choices) c.IsSelected = c == choice;
        Choice = choice;
    }

    /// <summary>A choice alone, or the words typed for "Khác" (or for a question without choices).</summary>
    public ReviewReply Reply() => Choice is { IsOther: false } choice ? new(Text, choice.Text, null) : new(Text, null, Note.Trim());
}

/// <summary>The open item: header, tabs, pictures, Claude's questions.</summary>
public sealed partial class ItemModel : ObservableObject
{
    private readonly ReviewViewModel _page;

    public ItemModel(ReviewItem item, ReviewViewModel page, string? tab = null)
    {
        _page = page;
        Item = item;
        Pictures = item.Files.Where(f => f.Kind == ReviewFileKind.Picture)
            .Select((f, i) => new PictureModel(i, f.Name, f.Caption, page.Files.Picture(item.Id, f.Name), ReviewViewModel.Size(f.Size)))
            .ToList();
        var tabs = new List<ReviewTab> { new("report", "Báo cáo", ReviewTabKind.Report) };
        if (Pictures.Count > 0) tabs.Add(new("pictures", $"Ảnh ({Pictures.Count})", ReviewTabKind.Pictures));
        foreach (var file in item.Files.Where(f => f.Kind is ReviewFileKind.Html or ReviewFileKind.Text))
            tabs.Add(new(file.Name, file.Name, file.Kind == ReviewFileKind.Html ? ReviewTabKind.Html : ReviewTabKind.Text, file));
        Tabs = tabs;
        Tab = tabs.Any(t => t.Key == tab) ? tab! : "report";
        Questions = item.Asks.Select((a, i) => new QuestionModel(i, item.Asks.Count, a, item.Answer?.Replies.ElementAtOrDefault(i), QuestionChanged)).ToList();
        Blocks = ReviewMarkdown.Parse(item.Body);
    }

    public ReviewItem Item { get; }
    public ReviewViewModel Page => _page;
    public string Id => Item.Id;

    /// <summary>Đóng on a temporary item: its view asks what to do (Lưu / Xoá / Huỷ).</summary>
    public event Action? CloseAsked;

    /// <summary>Lưu on a big item: its view asks first (the size, the sync quota).</summary>
    public event Action? SaveAsked;

    /// <summary>"Xoá khỏi mọi máy" on a saved item: its view asks first.</summary>
    public event Action? DeleteAsked;

    [RelayCommand]
    private void Save()
    {
        if (Item.Size > ReviewViewModel.SaveAskAbove) SaveAsked?.Invoke();
        else _page.Save(Id);
    }

    /// <summary>Lưu after the question about the size.</summary>
    public void SaveAnyway() => _page.Save(Id);

    [RelayCommand]
    private void DeleteSaved() => DeleteAsked?.Invoke();

    /// <summary>The files of this saved item are on their way from another device.</summary>
    public bool IsDownloading => _page.IsDownloading(Id);

    /// <summary>A saved item's files still to come from another device: how many.</summary>
    public int MissingFiles => Item.Files.Count(f => !File.Exists(Path.Combine(_page.Files.FolderOf(Id), f.Name)));

    [RelayCommand]
    private void Close() => _page.Close(this, () => CloseAsked?.Invoke());

    [RelayCommand]
    private void OpenFolder() => _page.OpenItemFolder(Id);

    /// <summary>⧉: this item in a window of its own.</summary>
    [RelayCommand]
    private void PopOut() => _page.PopOut(this);

    /// <summary>From its window back to the Review tab.</summary>
    [RelayCommand]
    private void ShowInTab() => _page.ShowInTab(this);
    public string Title => Item.Title;
    public string Eyebrow => _page.Meta(Item);
    public bool IsSaved => Item.Saved;
    public bool IsTemp => !Item.Saved;

    public string Summary
    {
        get
        {
            var size = ReviewViewModel.Size(Item.Size);
            return Item.Saved ? $"Đã lưu · {size} · đồng bộ sang các máy khác" : $"Tạm · {size} · chỉ trên máy này, {_page.Expiry(Item)}";
        }
    }

    public IReadOnlyList<ReviewTab> Tabs { get; }
    public bool HasTabs => Tabs.Count > 1;
    public string Tab { get; set; }
    public IReadOnlyList<MdBlock> Blocks { get; }
    public IReadOnlyList<PictureModel> Pictures { get; }
    public IReviewFiles Files => _page.Files;

    // ---- Claude's questions (a small button; the sheet shows them in full) ----

    public IReadOnlyList<QuestionModel> Questions { get; }
    public bool HasAsk => Questions.Count > 0;
    public bool CanAnswer => Item.Waiting;
    public bool IsAnswered => HasAsk && Item.Answer is not null;

    /// <summary>The small button's words.</summary>
    public string AskButton => IsAnswered ? "Đã trả lời" : Questions.Count > 1 ? $"Claude hỏi · {Questions.Count}" : "Claude hỏi";

    public string AnsweredAt => Item.Answer is { } a ? $"Anh đã trả lời lúc {_page.When(a.At)}. Session đang chờ thì Claude nhận ngay; nếu không, dán lời nhắn (nút chép ở trên) vào session. Khi Claude gửi lại, bản này cập nhật tại chỗ." : "";

    /// <summary>An agent waits for this item's answer now (it reaches it by itself).</summary>
    public bool IsAwaited => _page.IsAwaited?.Invoke(Item) == true;

    public IReadOnlyList<string> History => Item.History
        .Select((a, i) => $"Lần {i + 1} · {_page.When(a.At)}: {a}")
        .ToList();

    public bool HasHistory => Item.History.Count > 0;

    /// <summary>How many questions still need a reply before sending.</summary>
    public string SendHint
    {
        get
        {
            var left = Questions.Count(q => !q.IsReady);
            return left == 0 ? "" : Questions.Count == 1 ? "Chọn một câu trả lời" : $"Còn {left} câu chưa trả lời";
        }
    }

    private void QuestionChanged()
    {
        SendCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(SendHint));
    }

    /// <summary>Hùng's own words for Claude, under the questions: about nothing asked, never required.</summary>
    [ObservableProperty] private string _extraNote = "";

    /// <summary>The note sent with the answer (answered items).</summary>
    public string? AnsweredNote => Item.Answer?.Note;

    public bool HasAnsweredNote => !string.IsNullOrWhiteSpace(AnsweredNote);

    [RelayCommand(CanExecute = nameof(CanSend))]
    private void Send()
    {
        var replies = Questions.Select(q => q.Reply()).ToList();
        var note = string.IsNullOrWhiteSpace(ExtraNote) ? null : ExtraNote.Trim();
        // The message first, while the questions sheet is still on screen: answering refreshes the page.
        if (ReviewPrompt.For(Item with { Answer = new ReviewAnswer(DateTimeOffset.Now, replies, note) }) is { } prompt) Sending?.Invoke(prompt);
        _page.Answer(Id, replies, note);
    }

    /// <summary>The answer is about to be sent: the message for the Claude session (the questions sheet copies it).</summary>
    public event Action<string>? Sending;

    private bool CanSend() => CanAnswer && Questions.All(q => q.IsReady);
}
