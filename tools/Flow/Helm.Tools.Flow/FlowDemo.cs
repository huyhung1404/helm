namespace Helm.Tools.Flow;

public enum FlowDemoStage
{
    /// <summary>A real-sized story: branches tried, merged, dropped and reopened, a question open, Claude's new nodes.</summary>
    Story,

    /// <summary>A thousand nodes on many branches: how the waterfall opens and scrolls.</summary>
    Big,

    FirstRun,
}

/// <summary>Flows made up for the Gallery and the view's tests (no real data).</summary>
public static class FlowDemo
{
    public static FlowViewModel Model(FlowDemoStage stage, Action<Action>? post = null)
    {
        // A thousand nodes span about two months; a story about two weeks.
        var start = DateTimeOffset.Now.AddDays(stage == FlowDemoStage.Big ? -75 : -12);
        var at = start;
        var store = new FlowStore(new MemoryFlowLog(), () => at);
        var seen = new MemoryFlowSeen();
        void Step(double hours) => at = at.AddHours(hours);

        switch (stage)
        {
            case FlowDemoStage.Story:
                Story(store, seen, Step, () => at);
                break;
            case FlowDemoStage.Big:
                Big(store, Step, 1000);
                break;
        }
        at = DateTimeOffset.Now;
        return new FlowViewModel(store, seen, post ?? (a => a()));
    }

    /// <summary>
    /// Developer mode's "Dùng dữ liệu mẫu": made-up flows written into <paramref name="target"/> (the tool's test data),
    /// spread over the last two weeks. Returns how many events were added.
    /// </summary>
    public static int SeedInto(IFlowLog target)
    {
        var at = DateTimeOffset.Now.AddDays(-14);
        var log = new MemoryFlowLog();
        var store = new FlowStore(log, () => at);
        void Step(double hours) => at = at.AddHours(hours);
        Finished(store, Step);
        Story(store, new MemoryFlowSeen(), Step, () => at);
        Work(store, Step);
        var events = log.All();
        foreach (var e in events) target.Add(e);
        return events.Count;
    }

    /// <summary>A flow that ended: a backup plan picked, a branch dropped on the way.</summary>
    private static void Finished(FlowStore s, Action<double> step)
    {
        var f = s.CreateFlow("Chọn cách sao lưu cho máy chủ nhà", "Ổ cứng máy chủ báo lỗi SMART; chưa có bản sao lưu nào", ["Máy chủ"]);
        var main = s.Book.Flow(f)!.MainBranch;
        step(1);
        var idea = s.AddNode(f, FlowKind.Idea, "Sao lưu lên một ổ USB cắm sẵn");
        step(2);
        var (cloud, _) = s.Branch(f, idea, "Lên cloud", "Đẩy bản mã hoá lên một dịch vụ lưu trữ");
        step(3);
        s.AddNode(f, FlowKind.Work, "Tính phí: khoảng 40 nghìn mỗi tháng cho 200 GB", branchId: cloud);
        step(2);
        s.Drop(cloud, "Mạng nhà tải lên chậm: lần đầu mất gần hai ngày");
        step(4);
        s.Decide(f, "Ổ USB + một bản mỗi tháng mang lên công ty", "Nhanh, rẻ, vẫn có một bản ngoài nhà", branchId: main, considered: [cloud]);
        step(3);
        s.AddNode(f, FlowKind.Work, "Đã chạy thử khôi phục: lấy lại được cả thư mục ảnh");
        step(1);
        s.Complete(f, "Có sao lưu hằng đêm, đã thử khôi phục");
        step(20);
    }

    /// <summary>A work flow left mid-way: a crash, two guesses, a question for a colleague.</summary>
    private static void Work(FlowStore s, Action<double> step)
    {
        var f = s.CreateFlow("Game crash khi mở cửa hàng", "Báo cáo từ QA: mở cửa hàng lần thứ hai là văng, chỉ trên Android 12", ["iKame"]);
        var main = s.Book.Flow(f)!.MainBranch;
        step(1);
        s.AddNode(f, FlowKind.Work, "Tái hiện được trên máy ảo Android 12, không bị trên 14");
        step(1);
        var guess = s.AddNode(f, FlowKind.Idea, "Có thể do ảnh sản phẩm tải về chưa xong đã bị huỷ");
        step(1);
        var (cache, _) = s.Branch(f, guess, "Bộ nhớ đệm ảnh", "Tắt bộ nhớ đệm ảnh để thử");
        step(2);
        s.AddNode(f, FlowKind.Work, "Tắt rồi vẫn crash: không phải do ảnh", branchId: cache);
        step(1);
        s.Drop(cache, "Tắt bộ nhớ đệm vẫn crash");
        step(2);
        s.AddNode(f, FlowKind.Work, "Stack trace chỉ vào SDK quảng cáo khi mở lại màn hình");
        step(1);
        s.AddNode(f, FlowKind.Question, "SDK quảng cáo bản mới đã sửa lỗi này chưa?", body: "Cần hỏi team SDK; changelog không nói rõ.");
        step(1);
        s.EditBranch(main, next: "Nâng SDK quảng cáo lên bản mới rồi thử lại trên Android 12");
        s.AddNode(f, FlowKind.LeftOff, "Đang chờ team SDK trả lời; nhánh nâng SDK chưa bắt đầu");
    }

    private static void Story(FlowStore s, MemoryFlowSeen seen, Action<double> step, Func<DateTimeOffset> now)
    {
        var other = s.CreateFlow("Viết lại app chi tiêu", "App chi tiêu cũ chạy chậm trên điện thoại", ["Dự án riêng"]);
        step(2);
        s.AddNode(other, FlowKind.Work, "Đo được: mở màn hình tháng mất 1,8 giây");
        step(30);

        var f = s.CreateFlow("Tìm ghi chú theo ý nghĩa", "Tìm kiếm chỉ khớp đúng từng chữ; mình muốn gõ 'cái vụ tàu hoả' là ra", ["Notes"]);
        var main = s.Book.Flow(f)!.MainBranch;
        step(1);
        var talk = s.AddNode(f, FlowKind.Talk, "Thế nào là 'ý nghĩa' với một app ghi chú cá nhân", body: "Từ đồng nghĩa là chưa đủ; cả ý phải khớp được.");
        step(3);
        var idea = s.AddNode(f, FlowKind.Idea, "Tạo embedding cho mọi ghi chú ngay trên máy");
        step(2);
        var (cloud, _) = s.Branch(f, idea, "Embedding trên cloud", "Gửi ghi chú lên một API embedding", body: "Nhanh, nhưng ghi chú rời khỏi máy.");
        step(1);
        var (local, _) = s.Branch(f, idea, "Model nhỏ chạy trên máy", "Một model 30 MB chạy được trên điện thoại");
        step(5);
        s.AddNode(f, FlowKind.Work, "Đo model trên máy: 40 ms mỗi ghi chú trên PC", branchId: local);
        step(4);
        s.AddNode(f, FlowKind.Work, "Điện thoại: 180 ms mỗi ghi chú, chạy nền thì ổn", branchId: local);
        step(2);
        var q = s.AddNode(f, FlowKind.Question, "30 MB có quá nặng cho app điện thoại không?", branchId: local);
        step(6);
        s.Resolve(q, "Ổn: tải về lần đầu dùng, không gói trong app.");
        step(3);
        s.Decide(f, "Tạo embedding trên máy bằng model nhỏ", "Ghi chú không bao giờ rời máy; tốc độ đủ dùng.", branchId: main, considered: [cloud]);
        step(8);
        var (rank, _) = s.Branch(f, s.Book.Flow(f)!.Tail(main)!.Id, "Xếp hạng theo độ mới nữa", "Trộn độ gần nghĩa với độ mới");
        step(2);
        s.AddNode(f, FlowKind.Work, "Đã dựng chỉ mục cho 2.400 ghi chú trong 3 phút");
        step(5);
        s.AddNode(f, FlowKind.Work, "Thử trọng số độ mới 0,2", branchId: rank);
        step(1);
        s.Merge(rank, main, "Tìm kiếm xếp theo ý nghĩa, rồi tới độ mới", body: "Trọng số 0,2 vẫn giữ ghi chú cũ mà đúng ý ở trên cùng.");
        step(20);
        var (sync, _) = s.Branch(f, s.Book.Flow(f)!.Tail(main)!.Id, "Đồng bộ chỉ mục", "Dùng chung chỉ mục giữa các máy");
        step(2);
        s.Drop(sync, "Mỗi máy tự dựng trong vài phút; đồng bộ tốn hơn phần tiết kiệm được");
        step(10);
        s.AddNode(f, FlowKind.Talk, "Kết quả thấy đúng; chỉ trượt những ghi chú toàn ảnh");
        step(30);
        s.Reopen(sync, "Điện thoại mới mất 20 phút để dựng chỉ mục; dùng chung thì bỏ được bước đó");
        step(4);
        s.EditBranch(main, next: "Đọc chữ trong ảnh trước khi tạo embedding");
        s.AddNode(f, FlowKind.LeftOff, "Đang nghĩ về OCR: chạy trên máy, hay chỉ cho ảnh mới?");
        step(3);
        seen.Seen(f, now());
        step(5);
        s.AddNode(f, FlowKind.Work, "Đã xem các lựa chọn OCR: có hai cái chạy được trên điện thoại", by: FlowAuthor.Claude, session: "a1b2c3");
        step(1);
        s.AddNode(f, FlowKind.Question, "OCR hết ảnh cũ bây giờ, hay chỉ ảnh mới?", body: "Ảnh cũ khoảng 900 tấm, mất chừng một giờ chạy nền trên điện thoại.",
            by: FlowAuthor.Claude, session: "a1b2c3");
    }

    private static void Big(FlowStore s, Action<double> step, int nodes)
    {
        var f = s.CreateFlow("Một chặng đường dài", "Mấy tháng trời cho một vấn đề", ["Demo"]);
        var main = s.Book.Flow(f)!.MainBranch;
        var random = new Random(7);
        var live = new List<string>();
        var kinds = new[] { FlowKind.Work, FlowKind.Work, FlowKind.Talk, FlowKind.Idea, FlowKind.Work, FlowKind.Question, FlowKind.LeftOff };
        var count = 1;
        while (count < nodes)
        {
            step(random.NextDouble() * 3);
            var roll = random.Next(100);
            var book = s.Book.Flow(f)!;
            if (roll < 6 && live.Count < 4)
            {
                var from = book.Tail(main)!.Id;
                var (b, _) = s.Branch(f, from, $"Thử {count}", $"Một ý cần thử ({count})");
                live.Add(b);
            }
            else if (roll < 10 && live.Count > 0)
            {
                var b = live[random.Next(live.Count)];
                live.Remove(b);
                if (random.Next(2) == 0) s.Merge(b, main, $"Đã gộp lần thử ({count})");
                else s.Drop(b, $"Không trụ được ({count})");
            }
            else if (roll < 14)
            {
                s.Decide(f, $"Chốt bước {count}", "Vì nó đơn giản hơn");
            }
            else
            {
                var branch = live.Count > 0 && random.Next(3) == 0 ? live[random.Next(live.Count)] : main;
                s.AddNode(f, kinds[random.Next(kinds.Length)], $"Bước {count}: {Words(random)}", branchId: branch);
            }
            count = s.Book.Flow(f)!.Nodes.Count;
        }
    }

    private static string Words(Random random)
    {
        string[] words = ["đo", "lại", "đồng bộ", "bố cục", "điện thoại", "bộ nhớ đệm", "chỉ mục", "nhanh hơn", "ghi chú", "chọn", "một", "làn", "model", "giữ", "gọn hơn"];
        return string.Join(' ', Enumerable.Range(0, 4 + random.Next(6)).Select(_ => words[random.Next(words.Length)]));
    }
}
