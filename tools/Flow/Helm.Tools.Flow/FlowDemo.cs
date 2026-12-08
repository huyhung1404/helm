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

    private static void Story(FlowStore s, MemoryFlowSeen seen, Action<double> step, Func<DateTimeOffset> now)
    {
        var other = s.CreateFlow("Budget app rewrite", "The old budget app is slow on the phone", ["Side project"]);
        step(2);
        s.AddNode(other, FlowKind.Work, "Measured: 1.8 s to open the month view");
        step(30);

        var f = s.CreateFlow("Notes search that finds meaning", "Search only finds exact words; I want 'that thing about trains'", ["Notes"]);
        var main = s.Book.Flow(f)!.MainBranch;
        step(1);
        var talk = s.AddNode(f, FlowKind.Talk, "What counts as 'meaning' for a personal notes app", body: "Synonyms are not enough; whole ideas should match.");
        step(3);
        var idea = s.AddNode(f, FlowKind.Idea, "Embed every note on the device");
        step(2);
        var (cloud, _) = s.Branch(f, idea, "Embed in the cloud", "Send notes to an embedding API", body: "Fast, but notes leave the device.");
        step(1);
        var (local, _) = s.Branch(f, idea, "Small local model", "A 30 MB model that runs on the phone");
        step(5);
        s.AddNode(f, FlowKind.Work, "Benchmarked the local model: 40 ms a note on the PC", branchId: local);
        step(4);
        s.AddNode(f, FlowKind.Work, "Phone: 180 ms a note, fine in the background", branchId: local);
        step(2);
        var q = s.AddNode(f, FlowKind.Question, "Is 30 MB too much for the phone app?", branchId: local);
        step(6);
        s.Resolve(q, "Fine: download it on first use, not in the app.");
        step(3);
        s.Decide(f, "Embed on the device with the small model", "Notes never leave the device; speed is good enough.", branchId: main, considered: [cloud]);
        step(8);
        var (rank, _) = s.Branch(f, s.Book.Flow(f)!.Tail(main)!.Id, "Rank by recency too", "Mix how close and how recent");
        step(2);
        s.AddNode(f, FlowKind.Work, "Index built for 2,400 notes in 3 minutes");
        step(5);
        s.AddNode(f, FlowKind.Work, "Tried recency weight 0.2", branchId: rank);
        step(1);
        s.Merge(rank, main, "Search ranks by meaning, then recency", body: "Weight 0.2 kept old but exact notes on top.");
        step(20);
        var (sync, _) = s.Branch(f, s.Book.Flow(f)!.Tail(main)!.Id, "Sync the index", "Share the index between devices");
        step(2);
        s.Drop(sync, "Each device builds its own in minutes; syncing it costs more than it saves");
        step(10);
        s.AddNode(f, FlowKind.Talk, "Results feel right; misses are notes with only a picture");
        step(30);
        s.Reopen(sync, "A new phone takes 20 minutes to index; sharing would skip that");
        step(4);
        s.EditBranch(main, next: "Read the text in pictures before embedding");
        s.AddNode(f, FlowKind.LeftOff, "Thinking about OCR: on device, or only for new pictures?");
        step(3);
        seen.Seen(f, now());
        step(5);
        s.AddNode(f, FlowKind.Work, "Read the OCR options: two run on the phone", by: FlowAuthor.Claude, session: "a1b2c3");
        step(1);
        s.AddNode(f, FlowKind.Question, "OCR every old picture now, or only new ones?", body: "Old pictures: about 900, an hour of background work on the phone.",
            by: FlowAuthor.Claude, session: "a1b2c3");
    }

    private static void Big(FlowStore s, Action<double> step, int nodes)
    {
        var f = s.CreateFlow("A long road", "Months of work on one problem", ["Demo"]);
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
                var (b, _) = s.Branch(f, from, $"Try {count}", $"An idea to try ({count})");
                live.Add(b);
            }
            else if (roll < 10 && live.Count > 0)
            {
                var b = live[random.Next(live.Count)];
                live.Remove(b);
                if (random.Next(2) == 0) s.Merge(b, main, $"Merged try ({count})");
                else s.Drop(b, $"Did not hold up ({count})");
            }
            else if (roll < 14)
            {
                s.Decide(f, $"Decided step {count}", "Because it was simpler");
            }
            else
            {
                var branch = live.Count > 0 && random.Next(3) == 0 ? live[random.Next(live.Count)] : main;
                s.AddNode(f, kinds[random.Next(kinds.Length)], $"Step {count}: {Words(random)}", branchId: branch);
            }
            count = s.Book.Flow(f)!.Nodes.Count;
        }
    }

    private static string Words(Random random)
    {
        string[] words = ["measured", "the", "sync", "layout", "phone", "cache", "index", "faster", "notes", "picked", "a", "lane", "model", "kept", "smaller"];
        return string.Join(' ', Enumerable.Range(0, 4 + random.Next(6)).Select(_ => words[random.Next(words.Length)]));
    }
}
