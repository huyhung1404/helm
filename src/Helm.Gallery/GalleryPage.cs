using Avalonia.Controls;
using Helm.Core.Settings;
using Helm.Gallery.Pages;
using Helm.Modules.Tracker;
using Helm.Modules.Tracker.Ui;
using Microsoft.Extensions.Logging.Abstractions;

namespace Helm.Gallery;

/// <summary>
/// One Gallery entry: where it sits in the list, its title and how to build the real page over fake data. A tool's
/// page is the real view from Helm.Modules.&lt;X&gt;.UI with its real view model over in-memory stores; adding one is
/// one line here (and a reference to that .UI project). <paramref name="Framed"/>: shown inside PageFrame (title,
/// inset, scrolling) like a plain page; a glass page draws its own full-bleed background and scrolls itself.
/// </summary>
internal sealed record GalleryPage(string Group, string Name, string Title, Func<FakeModule, Control> Create, bool Framed = true)
{
    public string Label => $"{Group} · {Name}";

    public static IReadOnlyList<GalleryPage> All { get; } =
    [
        new("Home", "Busy day", "Home", _ => HomeDemo.Home(HomeStage.Busy), Framed: false),
        new("Home", "All clear", "Home", _ => HomeDemo.Home(HomeStage.AllClear), Framed: false),
        new("General", "PC", "General", _ => HomeDemo.General(desktop: true), Framed: false),
        new("General", "Phone", "General", _ => HomeDemo.General(desktop: false), Framed: false),
        new("General", "Tools (PC)", "General", _ => HomeDemo.General(desktop: true, section: "tools"), Framed: false),
        new("General", "Tools (phone)", "General", _ => HomeDemo.General(desktop: false, section: "tools"), Framed: false),
        new("General", "Updates (PC)", "General", _ => HomeDemo.General(desktop: true, section: "updates"), Framed: false),
        new("General", "Updates (phone)", "General", _ => HomeDemo.General(desktop: false, section: "updates"), Framed: false),
        new("Flow", "Story", "Flow", _ => new Helm.Tools.Flow.FlowView(Helm.Tools.Flow.FlowDemo.Model(Helm.Tools.Flow.FlowDemoStage.Story)), Framed: false),
        new("Flow", "1,000 nodes", "Flow", _ => new Helm.Tools.Flow.FlowView(Helm.Tools.Flow.FlowDemo.Model(Helm.Tools.Flow.FlowDemoStage.Big)), Framed: false),
        new("Flow", "First run", "Flow", _ => new Helm.Tools.Flow.FlowView(Helm.Tools.Flow.FlowDemo.Model(Helm.Tools.Flow.FlowDemoStage.FirstRun)), Framed: false),
        new("Review", "Report", "Review", _ => Helm.Tools.Review.ReviewDemo.View(Helm.Tools.Review.ReviewDemoStage.Report), Framed: false),
        new("Review", "Pictures", "Review", _ => Helm.Tools.Review.ReviewDemo.View(Helm.Tools.Review.ReviewDemoStage.Pictures), Framed: false),
        new("Review", "Picture viewer", "Review", _ => Helm.Tools.Review.ReviewDemo.View(Helm.Tools.Review.ReviewDemoStage.Viewer), Framed: false),
        new("Review", "Plan (HTML, second round)", "Review", _ => Helm.Tools.Review.ReviewDemo.View(Helm.Tools.Review.ReviewDemoStage.Page), Framed: false),
        new("Review", "Saved", "Review", _ => Helm.Tools.Review.ReviewDemo.View(Helm.Tools.Review.ReviewDemoStage.Saved), Framed: false),
        new("Review", "Close a temporary one", "Review", _ => Helm.Tools.Review.ReviewDemo.View(Helm.Tools.Review.ReviewDemoStage.Close), Framed: false),
        new("Review", "Questions", "Review", _ => Helm.Tools.Review.ReviewDemo.View(Helm.Tools.Review.ReviewDemoStage.Questions), Framed: false),
        new("Review", "Answered", "Review", _ => Helm.Tools.Review.ReviewDemo.View(Helm.Tools.Review.ReviewDemoStage.Answered), Framed: false),
        new("Review", "Picked (Shift)", "Review", _ => Helm.Tools.Review.ReviewDemo.View(Helm.Tools.Review.ReviewDemoStage.Picked), Framed: false),
        new("Review", "Own window", "Review", _ => Helm.Tools.Review.ReviewDemo.View(Helm.Tools.Review.ReviewDemoStage.Window), Framed: false),
        new("Review", "Settings", "Review", _ => Helm.Tools.Review.ReviewDemo.View(Helm.Tools.Review.ReviewDemoStage.Settings), Framed: false),
        new("Review", "Delete a saved one", "Review", _ => Helm.Tools.Review.ReviewDemo.View(Helm.Tools.Review.ReviewDemoStage.DeleteSaved), Framed: false),
        new("Review", "Saved elsewhere, downloading", "Review", _ => Helm.Tools.Review.ReviewDemo.View(Helm.Tools.Review.ReviewDemoStage.Downloading), Framed: false),
        new("Review", "Save a big one", "Review", _ => Helm.Tools.Review.ReviewDemo.View(Helm.Tools.Review.ReviewDemoStage.SaveBig), Framed: false),
        new("Review", "Empty", "Review", _ => Helm.Tools.Review.ReviewDemo.View(Helm.Tools.Review.ReviewDemoStage.Empty), Framed: false),
        new("Tracker", "With tasks", "Tracker", m => Tracker(m, seed: true), Framed: false),
        new("Tracker", "First run", "Tracker", m => Tracker(m, seed: false), Framed: false),
        new("Vault", "Unlocked", "Vault", m => VaultDemo.Create(m, VaultStage.Items), Framed: false),
        new("Vault", "Locked", "Vault", m => VaultDemo.Create(m, VaultStage.Locked), Framed: false),
        new("Vault", "First run", "Vault", m => VaultDemo.Create(m, VaultStage.Setup), Framed: false),
        new("Vault", "Emergency Kit", "Vault", m => VaultDemo.Create(m, VaultStage.Kit), Framed: false),
        new("Vault", "Empty", "Vault", m => VaultDemo.Create(m, VaultStage.Empty), Framed: false),
        new("Vault", "500 items", "Vault", m => VaultDemo.Create(m, VaultStage.Many), Framed: false),
        new("Auto-type", "Likely logins", "Vault", _ => VaultDemo.AutoType(AutoTypeStage.Likely), Framed: false),
        new("Auto-type", "Search", "Vault", _ => VaultDemo.AutoType(AutoTypeStage.Search), Framed: false),
        new("Auto-type", "No match", "Vault", _ => VaultDemo.AutoType(AutoTypeStage.NoMatch), Framed: false),
        new("Notes", "Wall", "Notes", m => NotesDemo.Create(m, NotesStage.Wall), Framed: false),
        new("Notes", "Open note", "Notes", m => NotesDemo.Create(m, NotesStage.Open), Framed: false),
        new("Notes", "Empty", "Notes", m => NotesDemo.Create(m, NotesStage.Empty), Framed: false),
        new("Scratch", "Wall", "Scratch", m => ScratchDemo.Create(m, ScratchStage.Wall), Framed: false),
        new("Scratch", "Details (phone)", "Scratch", m => ScratchDemo.Create(m, ScratchStage.Wall, detail: true), Framed: false),
        new("Scratch", "Empty", "Scratch", m => ScratchDemo.Create(m, ScratchStage.Empty), Framed: false),
        new("Habits", "Today", "Habits", m => HabitsDemo.Create(m, HabitsStage.Today), Framed: false),
        new("Habits", "Report", "Habits", m => HabitsDemo.Create(m, HabitsStage.Report), Framed: false),
        new("Habits", "Mark a day", "Habits", m => HabitsDemo.Create(m, HabitsStage.MarkDay), Framed: false),
        new("Habits", "Celebration", "Habits", m => HabitsDemo.Create(m, HabitsStage.Celebration), Framed: false),
        new("Habits", "Reason for skipped days", "Habits", m => HabitsDemo.Create(m, HabitsStage.Reason), Framed: false),
        new("Habits", "First run", "Habits", m => HabitsDemo.Create(m, HabitsStage.FirstRun), Framed: false),
        new("Habits", "Settings", "Habits", m => HabitsDemo.Create(m, HabitsStage.Settings), Framed: false),
        new("Missions", "Mission", "Missions", m => MissionsDemo.Create(m, MissionsStage.Mission), Framed: false),
        new("Missions", "Insights", "Missions", m => MissionsDemo.Create(m, MissionsStage.Insights), Framed: false),
        new("Missions", "Roadmap step", "Missions", m => MissionsDemo.Create(m, MissionsStage.Roadmap), Framed: false),
        new("Missions", "Paused", "Missions", m => MissionsDemo.Create(m, MissionsStage.Paused), Framed: false),
        new("Missions", "New mission", "Missions", m => MissionsDemo.Create(m, MissionsStage.NewMission), Framed: false),
        new("Missions", "Paste the answer", "Missions", m => MissionsDemo.Create(m, MissionsStage.Import), Framed: false),
        new("Missions", "New plan", "Missions", m => MissionsDemo.Create(m, MissionsStage.Replan), Framed: false),
        new("Missions", "Phase done", "Missions", m => MissionsDemo.Create(m, MissionsStage.PhaseDone), Framed: false),
        new("Missions", "Mission done", "Missions", m => MissionsDemo.Create(m, MissionsStage.MissionDone), Framed: false),
        new("Missions", "First run", "Missions", m => MissionsDemo.Create(m, MissionsStage.FirstRun), Framed: false),
        new("Missions", "Settings", "Missions", m => MissionsDemo.Create(m, MissionsStage.Settings), Framed: false),
        new("Bug reports", "List", "Bug reports", _ => BugReportsDemo.Create(BugReportsStage.List), Framed: false),
        new("Bug reports", "Agent asks", "Bug reports", _ => BugReportsDemo.Create(BugReportsStage.AgentAsks), Framed: false),
        new("Bug reports", "Fix to check", "Bug reports", _ => BugReportsDemo.Create(BugReportsStage.FixToCheck), Framed: false),
        new("Bug reports", "Crash", "Bug reports", _ => BugReportsDemo.Create(BugReportsStage.Crash), Framed: false),
        new("Bug reports", "Closed", "Bug reports", _ => BugReportsDemo.Create(BugReportsStage.Closed), Framed: false),
        new("Bug reports", "Black box", "Bug reports", _ => BugReportsDemo.Create(BugReportsStage.BlackBox), Framed: false),
        new("Bug reports", "Close sheet", "Bug reports", _ => BugReportsDemo.Create(BugReportsStage.CloseSheet), Framed: false),
        new("Bug reports", "Reopen sheet", "Bug reports", _ => BugReportsDemo.Create(BugReportsStage.ReopenSheet), Framed: false),
        new("Bug reports", "Picture", "Bug reports", _ => BugReportsDemo.Create(BugReportsStage.Picture), Framed: false),
        new("Bug reports", "Settings (phone)", "Bug reports", _ => BugReportsDemo.Create(BugReportsStage.Settings), Framed: false),
        new("Bug reports", "Empty", "Bug reports", _ => BugReportsDemo.Create(BugReportsStage.Empty), Framed: false),
        new("Bug reports", "Report form", "Bug reports", _ => BugReportsDemo.Create(BugReportsStage.Form), Framed: false),
        new("Bug reports", "Report form (phone)", "Bug reports", _ => BugReportsDemo.Create(BugReportsStage.FormPhone), Framed: false),
        new("Bug reports", "Report a crash", "Bug reports", _ => BugReportsDemo.Create(BugReportsStage.FormCrash), Framed: false),
        new("Bug reports", "Report sent", "Bug reports", _ => BugReportsDemo.Create(BugReportsStage.FormSent), Framed: false),
        new("Helm Keyboard", "Installed", "Helm Keyboard", _ => Helm.Tools.Keyboard.KeyboardDemo.View(Helm.Tools.Keyboard.KeyboardDemoStage.Installed), Framed: false),
        new("Helm Keyboard", "Not installed", "Helm Keyboard", _ => Helm.Tools.Keyboard.KeyboardDemo.View(Helm.Tools.Keyboard.KeyboardDemoStage.NotInstalled), Framed: false),
        new("Helm Keyboard", "Install failed", "Helm Keyboard", _ => Helm.Tools.Keyboard.KeyboardDemo.View(Helm.Tools.Keyboard.KeyboardDemoStage.Problem), Framed: false),
        new("Quick Capture", "Page", "Quick Capture", m => QuickCaptureDemo.Create(m, QuickCaptureStage.Page), Framed: false),
        new("Quick Capture", "Shortcut taken", "Quick Capture", m => QuickCaptureDemo.Create(m, QuickCaptureStage.ShortcutTaken), Framed: false),
        new("Quick Capture", "Capture box", "Quick Capture", m => QuickCaptureDemo.Create(m, QuickCaptureStage.Box), Framed: false),
        new("Quick Capture", "Capture box, no tool on", "Quick Capture", m => QuickCaptureDemo.Create(m, QuickCaptureStage.BoxNoTargets), Framed: false),
        new("Novel Reader", "Library", "Novel Reader", _ => Helm.Tools.NovelReader.Demo.NovelDemo.Create(Helm.Tools.NovelReader.Demo.NovelStage.Library), Framed: false),
        new("Novel Reader", "Library (phone)", "Novel Reader", _ => Helm.Tools.NovelReader.Demo.NovelDemo.Create(Helm.Tools.NovelReader.Demo.NovelStage.LibraryPhone), Framed: false),
        new("Novel Reader", "First run", "Novel Reader", _ => Helm.Tools.NovelReader.Demo.NovelDemo.Create(Helm.Tools.NovelReader.Demo.NovelStage.FirstRun), Framed: false),
        new("Novel Reader", "No dictionaries", "Novel Reader", _ => Helm.Tools.NovelReader.Demo.NovelDemo.Create(Helm.Tools.NovelReader.Demo.NovelStage.NoDictionaries), Framed: false),
        new("Novel Reader", "Adding a novel", "Novel Reader", _ => Helm.Tools.NovelReader.Demo.NovelDemo.Create(Helm.Tools.NovelReader.Demo.NovelStage.Adding), Framed: false),
        new("Novel Reader", "Reading", "Novel Reader", _ => Helm.Tools.NovelReader.Demo.NovelDemo.Create(Helm.Tools.NovelReader.Demo.NovelStage.Reading), Framed: false),
        new("Novel Reader", "Reading aloud", "Novel Reader", _ => Helm.Tools.NovelReader.Demo.NovelDemo.Create(Helm.Tools.NovelReader.Demo.NovelStage.ReadingAloud), Framed: false),
        new("Novel Reader", "Study mode", "Novel Reader", _ => Helm.Tools.NovelReader.Demo.NovelDemo.Create(Helm.Tools.NovelReader.Demo.NovelStage.Study), Framed: false),
        new("Novel Reader", "A word", "Novel Reader", _ => Helm.Tools.NovelReader.Demo.NovelDemo.Create(Helm.Tools.NovelReader.Demo.NovelStage.Word), Framed: false),
        new("Novel Reader", "A held sentence", "Novel Reader", _ => Helm.Tools.NovelReader.Demo.NovelDemo.Create(Helm.Tools.NovelReader.Demo.NovelStage.Sentence), Framed: false),
        new("Novel Reader", "Names", "Novel Reader", _ => Helm.Tools.NovelReader.Demo.NovelDemo.Create(Helm.Tools.NovelReader.Demo.NovelStage.Names), Framed: false),
        new("Novel Reader", "Wrong translations", "Novel Reader", _ => Helm.Tools.NovelReader.Demo.NovelDemo.Create(Helm.Tools.NovelReader.Demo.NovelStage.Reports), Framed: false),
        new("Novel Reader", "Report a wrong translation", "Novel Reader", _ => Helm.Tools.NovelReader.Demo.NovelDemo.Create(Helm.Tools.NovelReader.Demo.NovelStage.ReportForm), Framed: false),
        new("Novel Reader", "Chapters", "Novel Reader", _ => Helm.Tools.NovelReader.Demo.NovelDemo.Create(Helm.Tools.NovelReader.Demo.NovelStage.Chapters), Framed: false),
        new("Novel Reader", "Reading options", "Novel Reader", _ => Helm.Tools.NovelReader.Demo.NovelDemo.Create(Helm.Tools.NovelReader.Demo.NovelStage.Options), Framed: false),
        new("Novel Reader", "A novel", "Novel Reader", _ => Helm.Tools.NovelReader.Demo.NovelDemo.Create(Helm.Tools.NovelReader.Demo.NovelStage.Book), Framed: false),
        new("Novel Reader", "Download details", "Novel Reader", _ => Helm.Tools.NovelReader.Demo.NovelDemo.Create(Helm.Tools.NovelReader.Demo.NovelStage.Download), Framed: false),
        new("Novel Reader", "Settings", "Novel Reader", _ => Helm.Tools.NovelReader.Demo.NovelDemo.Create(Helm.Tools.NovelReader.Demo.NovelStage.Settings), Framed: false),
        new("Novel Reader", "Settings (phone)", "Novel Reader", _ => Helm.Tools.NovelReader.Demo.NovelDemo.Create(Helm.Tools.NovelReader.Demo.NovelStage.SettingsPhone), Framed: false),
        new("SSH", "Connected", "SSH", m => SshDemo.Create(m, SshStage.Connected), Framed: false),
        new("SSH", "Connected (phone)", "SSH", m => SshDemo.Create(m, SshStage.Phone), Framed: false),
        new("SSH", "Password", "SSH", m => SshDemo.Create(m, SshStage.Password), Framed: false),
        new("SSH", "AI agent tab", "SSH", m => SshDemo.Create(m, SshStage.Agent), Framed: false),
        new("SSH", "Server menu", "SSH", m => SshDemo.Create(m, SshStage.Menu), Framed: false),
        new("SSH", "Menu item form", "SSH", m => SshDemo.Create(m, SshStage.MenuForm), Framed: false),
        new("SSH", "Server key changed", "SSH", m => SshDemo.Create(m, SshStage.KeyChanged), Framed: false),
        new("SSH", "First run", "SSH", m => SshDemo.Create(m, SshStage.FirstRun), Framed: false),
        new("SSH", "Settings", "SSH", m => SshDemo.Create(m, SshStage.Settings), Framed: false),
        new("SSH", "Edit a server", "SSH", m => SshDemo.Create(m, SshStage.EditServer), Framed: false),
        new("Vocabulary", "Learn", "Vocabulary", m => VocabDemo.Create(m, VocabStage.Learn), Framed: false),
        new("Vocabulary", "Answer", "Vocabulary", m => VocabDemo.Create(m, VocabStage.Answer), Framed: false),
        new("Vocabulary", "Type the word", "Vocabulary", m => VocabDemo.Create(m, VocabStage.Typed), Framed: false),
        new("Vocabulary", "Fill the gap", "Vocabulary", m => VocabDemo.Create(m, VocabStage.Gap), Framed: false),
        new("Vocabulary", "Pinyin card", "Vocabulary", m => VocabDemo.Create(m, VocabStage.Pinyin), Framed: false),
        new("Vocabulary", "Card menu", "Vocabulary", m => VocabDemo.Create(m, VocabStage.CardMenu), Framed: false),
        new("Vocabulary", "Words", "Vocabulary", m => VocabDemo.Create(m, VocabStage.Words), Framed: false),
        new("Vocabulary", "Word page", "Vocabulary", m => VocabDemo.Create(m, VocabStage.Word), Framed: false),
        new("Vocabulary", "Chinese word", "Vocabulary", m => VocabDemo.Create(m, VocabStage.ChineseWord), Framed: false),
        new("Vocabulary", "Roots", "Vocabulary", m => VocabDemo.Create(m, VocabStage.Roots), Framed: false),
        new("Vocabulary", "Root practice", "Vocabulary", m => VocabDemo.Create(m, VocabStage.RootPractice), Framed: false),
        new("Vocabulary", "Family", "Vocabulary", m => VocabDemo.Create(m, VocabStage.Family), Framed: false),
        new("Vocabulary", "Analysis", "Vocabulary", m => VocabDemo.Create(m, VocabStage.AnalysisSheet), Framed: false),
        new("Vocabulary", "Add text", "Vocabulary", m => VocabDemo.Create(m, VocabStage.AddText), Framed: false),
        new("Vocabulary", "Text words", "Vocabulary", m => VocabDemo.Create(m, VocabStage.TextWords), Framed: false),
        new("Vocabulary", "Edit", "Vocabulary", m => VocabDemo.Create(m, VocabStage.Edit), Framed: false),
        new("Vocabulary", "Settings", "Vocabulary", m => VocabDemo.Create(m, VocabStage.Settings), Framed: false),
        new("Vocabulary", "Waiting", "Vocabulary", m => VocabDemo.Create(m, VocabStage.Waiting), Framed: false),
        new("Vocabulary", "First run", "Vocabulary", m => VocabDemo.Create(m, VocabStage.FirstRun), Framed: false),
        new("Vocabulary card", "A word", "Vocabulary card", m => VocabDemo.Create(m, VocabStage.CardWord), Framed: false),
        new("Vocabulary card", "Answer", "Vocabulary card", m => VocabDemo.Create(m, VocabStage.CardAnswer), Framed: false),
        new("Vocabulary card", "Asks the pinyin", "Vocabulary card", m => VocabDemo.Create(m, VocabStage.CardAsksPinyin), Framed: false),
        new("Vocabulary card", "Pinyin slipped", "Vocabulary card", m => VocabDemo.Create(m, VocabStage.CardPinyin), Framed: false),
        new("Vocabulary card", "Full details", "Vocabulary card", m => VocabDemo.Create(m, VocabStage.CardFull), Framed: false),
        new("Wallet", "Overview", "Wallet", m => WalletDemo.Create(m, WalletStage.Money), Framed: false),
        new("Wallet", "Transactions", "Wallet", m => WalletDemo.Create(m, WalletStage.Transactions), Framed: false),
        new("Wallet", "Stock-take", "Wallet", m => WalletDemo.Create(m, WalletStage.Checks), Framed: false),
        new("Wallet", "Quick add", "Wallet", m => WalletDemo.Create(m, WalletStage.QuickAdd), Framed: false),
        new("Wallet", "To categorize", "Wallet", m => WalletDemo.Create(m, WalletStage.ToCategorize), Framed: false),
        new("Wallet", "Add a transaction", "Wallet", m => WalletDemo.Create(m, WalletStage.Add), Framed: false),
        new("Wallet", "Transaction details", "Wallet", m => WalletDemo.Create(m, WalletStage.Details), Framed: false),
        new("Wallet", "Lent, borrowed…", "Wallet", m => WalletDemo.Create(m, WalletStage.DebtForm), Framed: false),
        new("Wallet", "Fund", "Wallet", m => WalletDemo.Create(m, WalletStage.Fund), Framed: false),
        new("Wallet", "New fund", "Wallet", m => WalletDemo.Create(m, WalletStage.FundForm), Framed: false),
        new("Wallet", "Debts", "Wallet", m => WalletDemo.Create(m, WalletStage.Debts), Framed: false),
        new("Wallet", "Person", "Wallet", m => WalletDemo.Create(m, WalletStage.Person), Framed: false),
        new("Wallet", "Add a debt", "Wallet", m => WalletDemo.Create(m, WalletStage.AddDebt), Framed: false),
        new("Wallet", "Goals", "Wallet", m => WalletDemo.Create(m, WalletStage.Goals), Framed: false),
        new("Wallet", "Goal", "Wallet", m => WalletDemo.Create(m, WalletStage.Goal), Framed: false),
        new("Wallet", "Insights", "Wallet", m => WalletDemo.Create(m, WalletStage.Insights), Framed: false),
        new("Wallet", "Settings", "Wallet", m => WalletDemo.Create(m, WalletStage.Settings), Framed: false),
        new("Wallet", "Phone setup", "Wallet", m => WalletDemo.Create(m, WalletStage.PhoneSetup), Framed: false),
        new("Wallet", "Phone settings", "Wallet", m => WalletDemo.Create(m, WalletStage.PhoneSettings), Framed: false),
        new("Wallet", "Credits", "Wallet", m => WalletDemo.Create(m, WalletStage.Credits), Framed: false),
        new("Wallet", "Credit", "Wallet", m => WalletDemo.Create(m, WalletStage.Credit), Framed: false),
        new("Wallet", "Pay later", "Wallet", m => WalletDemo.Create(m, WalletStage.PayLater), Framed: false),
        new("Wallet", "Split session", "Wallet", m => WalletDemo.Create(m, WalletStage.Split), Framed: false),
        new("Wallet", "Split form", "Wallet", m => WalletDemo.Create(m, WalletStage.SplitForm), Framed: false),
        new("Wallet", "First run", "Wallet", m => WalletDemo.Create(m, WalletStage.FirstRun), Framed: false),
        new("Wallet", "Goals first run", "Wallet", m => WalletDemo.Create(m, WalletStage.GoalsFirstRun), Framed: false),
        new("MCP consent", "Root command", "MCP consent", _ => McpConsentDemo.Create(McpConsentStage.RootCommand), Framed: false),
        new("MCP consent", "A change", "MCP consent", _ => McpConsentDemo.Create(McpConsentStage.Change), Framed: false),
        new("MCP consent", "Dangerous", "MCP consent", _ => McpConsentDemo.Create(McpConsentStage.Dangerous), Framed: false),
        new("Spaces", "Page · focused", "Spaces", _ => SpacesToolDemo.Page(Helm.Tools.Spaces.SpacesDemoStage.Focused), Framed: false),
        new("Spaces", "Page · no focus", "Spaces", _ => SpacesToolDemo.Page(Helm.Tools.Spaces.SpacesDemoStage.Normal), Framed: false),
        new("Spaces", "First run", "Spaces", _ => SpacesToolDemo.Page(Helm.Tools.Spaces.SpacesDemoStage.FirstRun), Framed: false),
        new("Spaces", "Edit a space", "Spaces", _ => SpacesToolDemo.Editor(), Framed: false),
        new("Spaces", "Always shown apps", "Spaces", _ => SpacesToolDemo.SharedPicker(), Framed: false),
        new("Spaces", "Settings", "Spaces", _ => SpacesToolDemo.Settings(), Framed: false),
        new("Spaces", "Overlay", "Spaces", _ => SpacesToolDemo.Overlay(Helm.Tools.Spaces.OverlayMode.Idle), Framed: false),
        new("Spaces", "Overlay · pointer over", "Spaces", _ => SpacesToolDemo.Overlay(Helm.Tools.Spaces.OverlayMode.Hover), Framed: false),
        new("Spaces", "Overlay · dropping a window", "Spaces", _ => SpacesToolDemo.Overlay(Helm.Tools.Spaces.OverlayMode.Dropping), Framed: false),
        new("Env Switch", "Page", "Env Switch", _ => ClaudeEnvToolDemo.Page(), Framed: false),
        new("Env Switch", "Switch a project", "Env Switch", _ => ClaudeEnvToolDemo.Switch(), Framed: false),
        new("Env Switch", "Profiles", "Env Switch", _ => ClaudeEnvToolDemo.Profiles(), Framed: false),
        new("Env Switch", "Edit a group", "Env Switch", _ => ClaudeEnvToolDemo.Group(), Framed: false),
        new("Env Switch", "Switch a group", "Env Switch", _ => ClaudeEnvToolDemo.GroupSwitch(), Framed: false),
        new("Deploy", "Page · running", "Deploy", _ => new Helm.Tools.Deploy.DeployView(Helm.Tools.Deploy.DeployDemo.Page(Helm.Tools.Deploy.DeployDemoStage.Running)), Framed: false),
        new("Deploy", "Page · next batch", "Deploy", _ => new Helm.Tools.Deploy.DeployView(Helm.Tools.Deploy.DeployDemo.Page(Helm.Tools.Deploy.DeployDemoStage.Next)), Framed: false),
        new("Deploy", "Page · failed", "Deploy", _ => new Helm.Tools.Deploy.DeployView(Helm.Tools.Deploy.DeployDemo.Page(Helm.Tools.Deploy.DeployDemoStage.Failed)), Framed: false),
        new("Deploy", "Page · finished", "Deploy", _ => new Helm.Tools.Deploy.DeployView(Helm.Tools.Deploy.DeployDemo.Page(Helm.Tools.Deploy.DeployDemoStage.Finished)), Framed: false),
        new("Deploy", "Page · versions", "Deploy", _ => DeployToolDemo.Page(Helm.Tools.Deploy.DeployTab.Versions), Framed: false),
        new("Deploy", "Page · history", "Deploy", _ => DeployToolDemo.Page(Helm.Tools.Deploy.DeployTab.History), Framed: false),
        new("Deploy", "Overlay · running", "Deploy", _ => DeployToolDemo.Overlay(Helm.Tools.Deploy.DeployDemoStage.Running, false), Framed: false),
        new("Deploy", "Overlay · problem", "Deploy", _ => DeployToolDemo.Overlay(Helm.Tools.Deploy.DeployDemoStage.Problem, false), Framed: false),
        new("Deploy", "Overlay · collapsed", "Deploy", _ => DeployToolDemo.Overlay(Helm.Tools.Deploy.DeployDemoStage.Running, true), Framed: false),
        new("Deploy", "Overlay · finished", "Deploy", _ => DeployToolDemo.Overlay(Helm.Tools.Deploy.DeployDemoStage.Finished, false), Framed: false),
        new("Deploy", "Batch prompt", "Deploy", _ => DeployDemo.Create(DeployStage.Batch), Framed: false),
        new("Deploy", "One item", "Deploy", _ => DeployDemo.Create(DeployStage.Single), Framed: false),
        new("Deploy", "General · token setup", "Deploy", _ => DeployDemo.Create(DeployStage.Setup), Framed: false),
        new("Deploy", "General · token ready", "Deploy", _ => DeployDemo.Create(DeployStage.Ready), Framed: false),
        new("Shell", "Menu open", "Helm", m => ShellDemo.Create(m, ShellStage.MenuOpen), Framed: false),
        new("Shell", "Menu as icons", "Helm", m => ShellDemo.Create(m, ShellStage.Rail), Framed: false),
        new("Shell", "Menu opens over the page", "Helm", m => ShellDemo.Create(m, ShellStage.Peek), Framed: false),
        new("Shell", "Search", "Helm", m => ShellDemo.Create(m, ShellStage.Search), Framed: false),
        new("Shell", "Search finds nothing", "Helm", m => ShellDemo.Create(m, ShellStage.SearchNothing), Framed: false),
        new("Shell", "Phone drawer", "Helm", m => ShellDemo.Create(m, ShellStage.Drawer), Framed: false),
        new("Shell", "Torn-off tab window", "Helm", m => ShellDemo.Create(m, ShellStage.TabWindow), Framed: false),
        new("Shell", "Sync states", "Helm", m => ShellDemo.Create(m, ShellStage.SyncStates), Framed: false),
        new("Base", "Controls", "Controls", _ => new ControlsPage()),
    ];

    private static Control Tracker(FakeModule module, bool seed)
    {
        var store = new TrackerStore(new MemorySynced<TrackerWorkspace>(), new MemorySynced<TrackerItem>(),
            new MemorySyncedLog<TrackerEvent>());
        if (seed)
        {
            var today = DateOnly.FromDateTime(DateTime.Today);
            var now = DateTimeOffset.Now;
            var list = store.AddWorkspace("Hôm nay");
            store.AddItem(list, new TrackerItemDraft("Trả tiền điện tháng 11", TrackerPriority.Urgent, today.AddDays(-1)));
            var aptis = store.AddItem(list, new TrackerItemDraft("Ôn Aptis phần Writing", TrackerPriority.High, DueAt: now.Date.AddHours(20)));
            store.Start(aptis);
            store.Complete(store.AddItem(list, new TrackerItemDraft("Đọc đề bài", ParentId: aptis)));
            store.Complete(store.AddItem(list, new TrackerItemDraft("Dàn ý 3 ý chính", ParentId: aptis)));
            store.AddItem(list, new TrackerItemDraft("Viết 150 từ", ParentId: aptis));
            store.AddItem(list, new TrackerItemDraft("Gửi báo cáo tuần", DueAt: now.Date.AddHours(17)));
            store.AddItem(list, new TrackerItemDraft("Gọi điện cho mẹ", DueDate: today.AddDays(1)));
            store.AddItem(list, new TrackerItemDraft("Đặt lịch nha sĩ", Notes: "Hỏi lịch sáng thứ Bảy"));
            store.AddItem(list, new TrackerItemDraft("Tưới cây", RepeatDaily: true, DueDate: today));
            store.Complete(store.AddItem(list, new TrackerItemDraft("Mua cà phê")));
            store.Complete(store.AddItem(list, new TrackerItemDraft("Sửa lỗi Backspace của bộ gõ")));

            var helm = store.AddWorkspace("Helm");
            store.AddItem(helm, new TrackerItemDraft("Chuyển Tracker sang Avalonia", TrackerPriority.High));
            store.AddItem(helm, new TrackerItemDraft("Thử DPI trên hai màn hình"));
            store.AddItem(helm, new TrackerItemDraft("Phát hành v0.87.0", DueDate: today.AddDays(-2)));

            var home = store.AddWorkspace("Nhà");
            store.AddItem(home, new TrackerItemDraft("Thay bóng đèn bếp"));
            store.AddWorkspace("Mua sắm");
        }

        var dir = Path.Combine(Path.GetTempPath(), "helm-gallery", Guid.NewGuid().ToString("N"));
        var settings = new SettingsStoreFactory(new HelmPaths(dir));
        var vm = new TrackerViewModel(store, settings, new AvaloniaUi(), new YesDialogs(), new NoClipboard(),
            new TrackerReminderService(store, settings), NullLogger<TrackerViewModel>.Instance);
        return new TrackerView(module, vm, new NoTrackerHost());
    }

    private sealed class NoTrackerHost : ITrackerPageHost
    {
        public void ExportCalendar(string ics) { }

        public void Opened() { }
    }
}
