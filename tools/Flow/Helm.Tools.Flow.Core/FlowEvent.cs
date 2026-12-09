namespace Helm.Tools.Flow;

/// <summary>
/// One entry of Flow's log. The log is only ever added to (never edited, never deleted): every flow, node and branch
/// is rebuilt from it, so Hùng on two devices and Claude can write at the same time without a conflict, and nothing is
/// ever lost. Events are ordered by their record id (time-sortable, given by the synced store).
/// One class for every kind of event: the fields a kind does not use stay null (JSON leaves them out).
/// </summary>
public sealed class FlowEvent
{
    /// <summary>What happened; one of <see cref="FlowEventType"/>.</summary>
    public string Type { get; set; } = "";

    /// <summary>The flow it belongs to.</summary>
    public string Flow { get; set; } = "";

    /// <summary>What it is about: the flow, node or branch id.</summary>
    public string Id { get; set; } = "";

    public DateTimeOffset At { get; set; }

    /// <summary>Who wrote it: <see cref="FlowAuthor.Me"/> or an agent ("claude").</summary>
    public string By { get; set; } = FlowAuthor.Me;

    public string? Title { get; set; }

    public string? Body { get; set; }

    /// <summary>A node's kind (<see cref="FlowKind"/>).</summary>
    public string? Kind { get; set; }

    /// <summary>A node's parents: one, or two for a merge.</summary>
    public List<string>? Parents { get; set; }

    /// <summary>The branch a node is on.</summary>
    public string? Branch { get; set; }

    /// <summary>A new branch's fork point (a node id).</summary>
    public string? From { get; set; }

    /// <summary>A flow's or branch's new state (<see cref="FlowState"/>, <see cref="BranchState"/>).</summary>
    public string? State { get; set; }

    /// <summary>Why: a dropped branch, a reopened one, a resolved question's answer.</summary>
    public string? Reason { get; set; }

    /// <summary>A branch that reopens a dropped one: the dropped branch's id.</summary>
    public string? Reopens { get; set; }

    /// <summary>A merged branch: the branch it went into.</summary>
    public string? Into { get; set; }

    /// <summary>A decision: the branches it weighed and did not take.</summary>
    public List<string>? Considered { get; set; }

    /// <summary>The agent session that wrote it (to open that session again).</summary>
    public string? Session { get; set; }

    /// <summary>A flow's project tags (Helm, Fairy, iKame…).</summary>
    public List<string>? Tags { get; set; }

    /// <summary>Links from a node: another flow's node ("flow:&lt;flow&gt;/&lt;node&gt;"), a note, a web page.</summary>
    public List<string>? Links { get; set; }
}

public static class FlowEventType
{
    public const string FlowCreated = "flow";
    public const string FlowEdited = "flow-edit";
    public const string FlowStateChanged = "flow-state";
    public const string NodeAdded = "node";
    public const string NodeEdited = "node-edit";
    public const string NodeResolved = "node-resolve";
    public const string BranchCreated = "branch";
    public const string BranchStateChanged = "branch-state";
    public const string BranchEdited = "branch-edit";
}

public static class FlowAuthor
{
    public const string Me = "me";
    public const string Claude = "claude";
}

/// <summary>A node's kind. Few on purpose: more and writing one starts with "which kind is this?".</summary>
public static class FlowKind
{
    public const string Start = "start";
    public const string Work = "work";
    public const string Idea = "idea";
    public const string Talk = "talk";
    public const string Decision = "decision";
    public const string Question = "question";
    /// <summary>"Điểm treo": a thought left half-way when work was cut off ("thinking X, about to try Y, stuck on Z").</summary>
    public const string LeftOff = "leftoff";
    public const string End = "end";

    public static IReadOnlyList<string> All { get; } = [Start, Work, Idea, Talk, Decision, Question, LeftOff, End];

    /// <summary>The kinds someone adds by hand or by agent (Start and End come with the flow).</summary>
    public static IReadOnlyList<string> Addable { get; } = [Work, Idea, Talk, Decision, Question, LeftOff];

    public static bool IsValid(string? kind) => kind is not null && All.Contains(kind);

    /// <summary>Waits for an answer until resolved.</summary>
    public static bool IsOpenable(string kind) => kind is Question or LeftOff;

    public static string Label(string kind) => kind switch
    {
        Start => "Bắt đầu",
        Work => "Đã làm",
        Idea => "Ý tưởng",
        Talk => "Bàn bạc",
        Decision => "Quyết định",
        Question => "Câu hỏi",
        LeftOff => "Đang dở",
        End => "Kết thúc",
        _ => kind,
    };
}

public static class FlowState
{
    public const string Active = "active";
    /// <summary>Finished: archived, and reopened at any time.</summary>
    public const string Done = "done";
}

public static class BranchState
{
    public const string Active = "active";
    public const string Paused = "paused";
    /// <summary>Not taken. Kept forever with its reason; reopened as a new branch.</summary>
    public const string Dropped = "dropped";
    public const string Merged = "merged";

    public static bool IsLive(string state) => state is Active or Paused;
}
