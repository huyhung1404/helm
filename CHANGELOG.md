# Changelog

All notable changes to Helm. The top section is used as the GitHub release body and as the Velopack release notes.
Format: [Keep a Changelog](https://keepachangelog.com), versions follow [SemVer](https://semver.org).

## [Unreleased]

### Fixed
- A settings change is no longer lost now and then when two saves of the same file met (the timed one and one at closing).

## [0.116.0] - 2026-12-25

### Added
- Releases: what failed can run again from Deploy, with a new pattern, without a new version (SDK 1.6, for the next Deploy).
- A release gives a failed test one more try: it goes on when the test passes, and names it either way.

### Fixed
- A release is followed with the release token to its end. Until now the token was dropped after the last approval, and
  GitHub's 60 reads an hour could run out before the release was done ("403" in Deploy).
- Stopping a batch cancels its runs on GitHub: the batch closed before the cancel went out.
- Sync no longer waits longer than its short pause while changes keep coming: a change made at the very moment a sync was
  due set its timer again, and a steady stream could hold the sync back time after time.

## [0.115.0] - 2026-12-24

### Changed
- Novel Reader on Android has the new look its PC package got in 0.1.2: an ink-wash page, the novels on a 3D bookshelf,
  painted heads and sheets in the same style; the reading text itself is unchanged. All its text is in Vietnamese, the
  Lens and the playback notification included.
- The release prompt and General's release setup (the token, the 9-dot pattern) look like the Deploy tool's harbour: the
  items wait as ships behind a locked boom, the pattern is drawn on a sea chart. Their text is in Vietnamese. What is
  checked and asked before a release is the same.

### Fixed
- Developer mode loads a new build when only a tool's second assembly changed (its page, in a tool split in parts):
  it compared the entry assembly alone, so such a change was built but never shown.

## [0.114.0] - 2026-12-23

### Added
- Developer mode can run a tool's build on its real data instead of a copy (General → Tools → Develop… asks; AI agents
  pass `real_data` to `tool_dev_on`). Its changes sync like the installed version's; the DEV band says "REAL data" and
  has no "Reset test data". A copy stays the default.

## [0.113.0] - 2026-12-23

### Changed
- Novel Reader is a tool package on the PC (id `novel`): it updates on its own from General → Tools, without a Helm
  release. Until its package arrives (`tool/novel/v0.1.0`, right after this release), a PC on this version has no Novel
  Reader. When it starts the first time, Helm moves what Novel Reader kept on the PC to the package's folder: settings,
  dictionaries, the scraper's Edge profile (logins to sites stay) and the VieNeu voice (no new download). Novels, names
  and reading places sync as before.
- Android keeps Novel Reader built in, on the same code as the PC's package; the phone gets the package later.
- Novel Reader's settings sheet no longer has an on/off switch: General → Tools turns it on and off, as every package.
- Vocabulary no longer says words aloud (that was Novel Reader's voice); YouGlish stays.

### Added
- Tool SDK 1.5: the device's name, handing text to another tool (a held sentence's words to Vocabulary),
  notifications that open the tool, the blob store's local side (evict, discard, waiting uploads) and its errors, MCP
  argument helpers, and pinned downloads (a model, a voice).
- Helm moves a former built-in tool's files to its package's places once (ToolMoves), and runs an SDK tool compiled into
  an app (Android's Novel Reader, the agent part of Novel Reader in Fairy's connector).

### Fixed
- Vault with many items: opening it, typing a search and clearing it no longer wait on the whole vault each time
  (a list of 500 items took minutes to appear after a restore or a big sync, one refresh per record; a cleared search
  took 2.6 s). The list builds only the rows in view and keeps the open item while something else changes.
- Vault on a phone: the header is one row (the buttons beside the title), an open item gets the whole page (no
  sections or warnings above it), the chosen section stays in view (the trash was off screen), long titles wrap
  ("Save your Emergency Kit" was cut), a field's type no longer reads "Usernam", "Remove icon" shows only when there
  is an icon, and the guide's headings are no longer cut at the top. Held sideways, the header shrinks and warnings
  keep to two lines.
- Sheets on a short screen (a phone held sideways) use nearly all the height, in every tool.

## [0.112.0] - 2026-12-14

### Removed
- Window Zones (a PC). Spaces takes its place: a tool package, installed from General → Tools once it is released,
  that keeps each project's windows together and shows only that project's windows on one hotkey. Window Zones held
  Ctrl+Alt+1…9, which Spaces uses. Zones saved by Window Zones stay on disk, unused.

## [0.111.0] - 2026-12-10

### Added
- General → Releases (a PC): a GitHub token that approves releases, sealed on this PC under a 9-dot pattern
  (fine-grained, this repository only; five wrong patterns wipe it). Groundwork for releasing Helm and tools from
  Helm with one pattern per batch (docs/deploy.md).
- Tool SDK 1.4: `IReleaseGate` for the Deploy tool. A batch shows what changed in its workflows, then takes the
  pattern, and approves only the runs it names. In developer mode it only reaches a test repository.
- Developer mode over MCP (a PC): AI agents can list the tools (`tools_list`) and turn developer mode on, rebuild and
  turn it off for a tool (`tool_dev_on`, `tool_dev_rebuild`, `tool_dev_off`). Helm asks before turning it on, every
  time, and shows the folder.

## [0.110.0] - 2026-12-09

### Fixed
- An AI agent connected to Helm keeps reaching a tool after the tool is updated or rebuilt in developer mode: its
  calls go to the version in use now, not the one in use when it connected (Review's `review_wait` no longer waits
  forever after a rebuild).

## [0.109.0] - 2026-12-09

### Added
- Tool SDK 1.3, for tool packages such as Review: a folder of the tool's own on this device, large synced files,
  bringing the tool's tab to the front, windows of its own on a PC, and pages from a folder in a web view (WebView2 on
  a PC, Android's WebView; no network unless the tool asks).

### Changed
- A removed tool keeps its row in General → Tools only while it can be installed again; once the tools list no longer
  offers it, it leaves the list. Its row shows its real name, not its id.

### Fixed
- Developer mode → New tool… takes a tool's own folder (tools/<Name>/): the project named in its tool.json is built.

## [0.108.0] - 2026-12-09

### Added
- A tool package can be removed: its ⋯ menu in General → Tools has "Remove…" (asks first). It undoes what it set up
  outside Helm (Helm Keyboard leaves the keyboard list), leaves the menu when Helm restarts and does not come back with
  updates. Its data stays, and "Install again" brings it back.
- Tool SDK 1.2: a tool can undo what it set up outside Helm when it is removed (`IToolRemoval`).

### Changed
- General → Tools: tool packages sit in the same list as every other tool, with their version on the second line and a
  ⋯ menu (go back to a kept version, developer mode, remove). A package that did not load shows why, in red. Developer
  mode is one row under the list.
- General → Updates: the tools card is one short line per tool (version and state, Update when one is offered, its
  auto-update switch), with the check and Restart Helm on the last line.
- General → Updates says when a tool updated while Helm was open ("Updated to 0.1.1 at 13:54, without a restart"),
  instead of saying nothing.

## [0.107.0] - 2026-12-09

### Changed
- **Helm Keyboard is a tool package now** (General → Tools), released on its own instead of with Helm. Its settings
  and the keyboard each app and web site keeps carry over. It updates itself while every app stays open: a new
  version reaches apps that are already open at once, with no restart.
- Helm Keyboard no longer switches the language when another program (an AI agent driving the keyboard, a test runner)
  sends Ctrl+Shift: only keys you press count.
- In Helm and other apps of its kind, a word being typed is no longer lost when you click a button (Send, +) right
  after it, and a space after a word can no longer come out twice. In VS Code, Enter sends at once instead of needing
  a second press.
- The shortcut of one's own for switching keyboards is gone: left Ctrl+Shift or right Ctrl.

### Added
- Tool SDK 1.1: a tool can run work in the background while it is on, and carry files that are not .NET assemblies
  (native DLLs) in its package.

### Fixed
- Developer mode's Release… no longer refuses a tool split into several assemblies (its view using its own core):
  the package check now lets a tool's own assemblies use each other.
- On a PC, the preview channel now also gets stable releases: it checks both and offers whichever is newer
  (before, a stable release that came out after the last preview never showed up there). A stable version installed
  this way stays until a newer preview or stable comes out.

## [0.106.0] - 2026-12-08

### Changed
- **Tool updates are in General → Updates**, under Helm's own update. Each tool has its own row: its icon, its
  version, and its state as a tag (up to date, a new version out, ready after a restart, needs a look). Each tool
  chooses whether it updates automatically; with that off, a new version waits there with "Update to x" until you
  want it. "Check now", and on a PC "Restart Helm" when a new tool or version is waiting. General → Tools keeps the
  installed tools (versions, going back to the one before, developer mode).

### Fixed
- "Restart Helm to add it" no longer disappears after the next check for updates (6 hours later) while the new tool
  is still waiting.

## [0.105.0] - 2026-12-08

### Fixed
- **Tool updates are found.** Helm now reads new tool versions from where CI publishes them (the repository's
  `tool-packages` branch); 0.104.0 looked for them in a place CI cannot write to.

## [0.104.0] - 2026-12-08

### Added
- **Developer mode for tool packages (PC).** General → Tools → Develop… runs a tool from its source folder: Helm
  builds it after every change and loads it again in place, in about a second. The tool works on a copy of its data
  that never syncs, so your real data is not touched; "Reset test data" copies the real data again. A DEV band on the
  tool's page shows the last build and its errors. Turning it off goes back to the installed version.
- **Tool packages update on their own.** Helm checks for new tool versions soon after it starts and every 6 hours,
  on its own update channel (Stable or Preview), and installs them without a Helm update. On a PC a tool switches at
  once, or shows "Reload" when its page is open; on a phone the new version runs from the next start. General → Tools
  shows when Helm last checked, with "Check now".
- **Release a tool from developer mode.** "Release…" on the DEV band checks and builds the tool, commits its new
  version and pushes a tool tag; CI publishes it after approval, and Helm then runs the released version and leaves
  developer mode.

## [0.103.0] - 2026-12-08

### Added
- **Tool packages.** Helm can now load a tool as a signed package, on Windows and Android, so a tool can be updated
  without a new Helm release. A package is installed only when its signature and its files check out. Helm keeps the
  last three versions: when a tool fails to open twice in a row, Helm goes back to the version before.
  General → Tools lists each package with its version and any problem, and offers "Use" the previous version.
- **Helm.Sdk 1.0** for writing such tools: a page, synced data, settings, MCP tools and notifications.

## [0.102.0] - 2026-12-08

### Added
- **Wallet: ACB's balance e-mail.** Helm reads Gmail's notification of ACB's "Dich vu bao so du tu dong" e-mail on the
  phone. Only an e-mail for one of your own ACB accounts counts (anyone can send a look-alike); the same transaction
  from ACB's app and from the e-mail is saved once.

### Fixed
- **Wallet: Techcombank's Zalo messages are saved.** Zalo's notification leaves the balance out, so every message was
  put aside as unread. A message now counts when it names your own Techcombank account; a group chat never does.
- **Wallet: each Zalo message once.** Zalo shows every message not read yet again in each new notification. Helm reads
  each message once while the notification shows it, forgets it when it is gone, and a transaction you deleted does not
  come back.
- **Wallet:** Techcombank's card labels without a colon ("Nội dung" on its own line) are read.
## [0.101.0] - 2026-12-07

### Added
- **Wallet: Techcombank from Zalo.** Techcombank's balance changes are read from its Zalo account. A Zalo message counts
  only when it says the balance after it (anyone can name a chat "Techcombank").
- **Wallet: "Trả bằng" when a Goal is bought.** Pick the payment the bank already notified: it becomes the purchase,
  nothing is taken a second time. Undo gives it back its own category.
- **Wallet: accounts in "Thêm giao dịch".** Say which account the money moved in; a transfer asks both accounts and
  uses a side the bank already notified.

### Fixed
- **Wallet: transfers between your own accounts no longer make money appear.** Each transfer has two sides. When one
  bank notifies and the other is late (ACB), Helm writes the other side as "chưa báo"; the bank's notification takes
  its place when it comes. A money in and out of the same amount (1tr and up) in two of your accounts within 3 days is
  taken for a transfer by itself, and one you filed once is known the next time.
- **Wallet: what an account holds** is the newest of your stock-take and the bank's balance.
- **Helm Keyboard no longer jumps to Chinese.** Windows started every new window with the Chinese input method set as
  its default (Sogou), and Ctrl+Space (VS Code's and Unity's suggestions) turned Chinese on. Helm Keyboard is the
  default for new windows again at every start, and Ctrl+Space is off while it is installed.
- **Helm Keyboard: Enter after a composed word** reaches the app once (no second Enter in VS Code).
- **Vocabulary on the PC:** once the meaning shows, Enter is "Nhớ" and Escape is "Quên".
- **Vault on a phone held sideways:** a field's name no longer sits under its type.
- **Android:** a crash on the Java side is kept in the black box, and opening a Goal from its widget cannot close Helm.
## [0.100.0] - 2026-12-02

### Removed
- **Slack Report.** Fairy reads, sorts and drafts the user's Slack now, and agents use Slack through Fairy's own
  MCP tools (`fairy_slack_*`). The Slack Report tool, its four MCP tools (`slack_conversations`,
  `slack_messages`, `slack_post`, `slack_wait_replies`) and the Claude Code runner it used are gone. Its old
  files on the PC (`%LOCALAPPDATA%\Helm\settings\slackbot\`, `slackbot.json`) are no longer read and can be
  deleted.

## [0.99.0] - 2026-12-02

### Added
- **Wallet: Tín dụng.** A new tab for credit cards, loans and SPayLater, each with its own picture.
  - Credit card: spending counts when you pay with the card; paying the card off is not spending again. Its account is
    left out of Kiểm kê. Each bill shows what is still to pay and by when.
  - Loan: Helm makes the schedule (dư nợ giảm dần, gốc đều or lãi phẳng; a loan already half paid starts where it is).
    Only each instalment's interest is spending. A flat-rate loan shows its real yearly rate.
  - SPayLater: type "350k áo khoác spl" in the + sheet, or "2tr tai nghe spl6" for 6 instalments. Each purchase is
    spending at once; Helm builds the monthly bill (purchases whole, instalments with their fee). Paying the bill
    counts only the fees.
  - "Chuyển trả góp" turns a card or SPayLater purchase into 3, 6, 9 or 12 instalments.
  - Pay a credit from the transaction that paid it: "Trả nợ tín dụng".
- **Wallet: split sessions (ứng trước, chia tiền).** Paid for friends? Open the payment, "Ứng trước, chia tiền".
  - It is not spending while you wait. Money paid back is suggested in one tap ("Trả lại: Hà · Nhậu tối qua").
  - Close the session: what was not paid back is your spending; whoever did not pay, you treat.
- **Wallet: Tiền hiện có card** first on Tổng quan: all your money, each account with its picture.
- **Wallet: Chi bắt buộc card:** next month's must-pays (rent and other monthly bills, loan instalments, card and
  SPayLater bills), and what this month still has to pay.
- **Wallet: pictures for banks and wallets.** Tap an account's picture in Kiểm kê (or a credit's) to pick or take one.
- **AI tools** for credits, SPayLater, split sessions, the month's must-pays and the overview's layout.

### Changed
- **Wallet: one money figure.** The widget, Tổng quan and Goals now show the same money as Kiểm kê, less what is set
  aside for Goals (it counts as spent there, not in Đã chi). After a stock-take the widget shows what you counted.
- **Wallet: the overview's layout syncs.** Card order and sizes are the same on the PC and the phone.

### Fixed
- **Wallet: overview cards cut off on the right** on screens scaled to 125% or 150%.

## [0.98.0] - 2026-12-02

### Added
- **Wallet: Tổng quan, a wall of cards.** The first page is now cards like Wallet's own widgets: spent, money in, Net,
  funds left, what waits for a category, and one card per bill, goal and fund. Most important first; a new card goes
  where it matters and "Xếp theo đề xuất" sorts them again. Drag a card to move it, drag its corner to resize it: its
  layout changes with its size. A bill's state (Đã trả, Trễ 1 ngày…) always stands at the card's top right. Tap a card
  to go where it leads.
- **Wallet: Kiểm kê (stock-take).** Type the money really in each account and in cash; Helm compares it with the last
  count plus every transaction since, and you write the difference down right there, or the rest in one tap. Money in
  Goals is still in the accounts and is counted. Every transaction waiting for a category is listed there too.
- **Wallet: transactions on their own page,** with search and Chi/Thu filters.
- **Wallet: a floating + button** opens a quick sheet: amount and note in one line, Chi or Thu, frequent categories,
  today, yesterday or the day before.
- **Android: a card dragged to the bottom becomes a home-screen widget.** New Bills widget (one bill or the month's,
  late ones first); each Goal widget now keeps its own goal.

### Changed
- **Wallet speaks Vietnamese** (names such as Wallet, Funds, Goals and Net stay), built-in categories too; charts move.

### Removed
- **Android: the balance-gap notification.** It fired when a bank's notification was only late; Kiểm kê replaces it.

## [0.97.1] - 2026-12-01

### Fixed
- **Vocabulary: only a word typed wrong counts as a mistake.** Pressing "Show meaning" on a word you have not learned
  yet, then Forgot, was kept as a mistake, so AI agents told you off for it. Now only an answer you typed and got wrong
  (the word or its pinyin, wrong or close) is a mistake; Forgot with nothing typed is a word still to learn. When the
  word comes back is unchanged.

## [0.97.0] - 2026-11-30

### Added
- **Vocabulary keeps your mistakes.** Each answer now keeps what you typed, how the card asked and where you answered
  (PC or phone). AI agents read your mistakes with every earlier one (`vocab_mistakes`) and write what you get wrong
  and how to remember it (`vocab_save_mistake_note`); the note shows with the answer as "Your usual mistake", and the
  often-forgotten follow-ups carry it so a new mnemonic aims at what keeps going wrong.

### Changed
- **Vocabulary: new words keep coming.** While new words wait, one card in three is a new word, even with words due.
  A word forgotten more than three times in a day no longer comes back every 10 minutes: it waits until tomorrow.
- **Vocabulary: the pop-up card goes only with an answer.** No Close button on the PC or the phone, and the card no
  longer goes away by itself after 90 seconds. "Open in Helm" opens the word and leaves the card up. The phone still
  takes it away when the screen goes off or turns sideways.

### Fixed
- **Helm Keyboard: Enter no longer loses the word.** In apps that take Vietnamese as a composition (Helm's own windows,
  such as the vocabulary card, and Explorer's rename box), a word ended with Enter, Tab or an arrow was dropped; only a
  space kept it. The word now goes in first, then the key.

## [0.96.0] - 2026-11-27

### Removed
- **Helm's AI in the tools.** Helm no longer asks an AI of its own inside Vocabulary, Novel Reader, Wallet, Tracker or
  Notes. Fairy does this work now, through Helm's tools: it breaks your new words down, suggests the translations of
  the sentences you marked wrong, and files your new transactions. What changes on screen:
  - Vocabulary: no "Analyze now", "Suggest 3 more words", Claude model or "break new words down by itself"; a word
    added on the phone is no longer analysed there. Analysis still shows what waits, and when an AI agent is at work.
  - Novel Reader: the name scan finds names from how words are used (as before without AI); the AI name scan and
    explaining a held sentence are gone with no replacement (the held sentence still shows its pinyin, says it, and
    sends its word to Vocabulary). "Ask Claude Code" on the reports is gone; Fairy's suggestions show as before.
  - Wallet: the history's sure category still comes first, on the PC and in the phone's "What was it?"; no more AI
    pick or "+ new category" chip. "Read with AI" on the notifications Helm could not read is gone (copy one and add
    it by hand).
  - Tracker and Notes: "Split into steps" and "Make tasks" are gone; the lines of a note that became tasks still show
    when their task is done.
  - The text actions on a selection (translate, rewrite…), already off since 26/11, are gone.
- **The rest of Helm's own AI.** Helm has no AI of its own any more: no API keys, no agents on the PC (Claude Code,
  Codex, Grok) taking the phone's jobs, no VPS worker, no costs book, no model lists, no prompts from the Skill Hub,
  no AI settings. You talk to Fairy, and Fairy works through Helm's tools, which all stay. The AI records synced
  before (your keys, the usage, the old jobs and briefs, the features' choices) stay on your sync server, untouched:
  Helm no longer reads them, and deleting them is up to you.
- **Fairy's connector:** a new box no longer syncs "ai" by default; a `connector.json` that lists `ai` keeps working.
- **Android: the microphone and alarm permissions** Ask Helm used are no longer asked for.

## [0.95.0] - 2026-11-27

### Added
- **Fairy can file your new transactions.** A new agent tool, `wallet_unfiled`, lists the transactions waiting for a
  category, with the categories that fit, the ones you filed like them and the history's sure pick; Fairy files them
  through `wallet_update_transaction` (Undo works as before).

- **Fairy can suggest translations in Novel Reader.** Fairy's connector serves the reports of wrong translations and
  the novels' names (`novel.`, without the dictionaries or the novels' texts), so Fairy suggests the translations of the
  sentences you marked; a suggestion never replaces your own.

### Changed
- **Android: a transaction filed elsewhere stops asking "what was it?"** When a sync brings a transaction that Fairy or
  the PC filed, its question on the phone goes away.

### Removed
- **What was left of Ask Helm.** Its card went in 0.94; now its engine goes too (its tools, photos, web search, model
  sheet, and the PC's side that ran its turns): you talk to Fairy now, and Fairy does these things through Helm's tools.
  Helm's other AI features (word analysis, translations, explaining a sentence, filing and reading bank notifications)
  work as before, on your PC's agents first and the API last.
- **Helm's automatic jobs and their briefs.** The PC no longer writes the morning brief, the evening review, the weekly
  spending, the habit coach, the important days, note titles or the Scratch tidy-up, and the phone no longer shows their
  notifications: Fairy does these now. The agent tools that read and set them (`ai_briefs`, `ai_brief_undo`,
  `ai_auto_jobs`, `ai_auto_job_set`) are gone too. The briefs already written stay on your sync server, untouched.

## [0.94.1] - 2026-11-27

### Fixed
- **Android: no empty band over the top bar.** The space for the status bar was left twice (Avalonia 12 now leaves it
  too); Helm's background now runs under the status bar.

## [0.94.0] - 2026-11-27

### Fixed
- **The window buttons work again** on the PC: minimize, maximize (and restore) and close.
- **Switching tabs is smooth.** Helm's background no longer drifts: it repainted the whole window 20 times a second, on
  the PC and the phone. A page now fades in quickly instead of coming into focus through a blur.
- **The sync button turns when you press it**, for at least a moment, even when the sync is over at once.
- **Searching starts as you type**, in the title bar and in every tool's search, also while Helm Keyboard is still
  composing a word (before, it waited for Enter).
- **Scratch on the phone**: the search has its own row, the buttons under it, so it is never squeezed.
- **Motion no longer slows Helm down.** Turning glyphs and loading placeholders run on the graphics thread and stop while
  hidden (Vocabulary's busy glyphs turned even when hidden); a fund jar's water moves for a moment after a change, then
  rests (it moved forever); opening or closing the menu lays the page out once and slides it, instead of every frame; a
  page fades in as one picture.

### Changed
- **The tool pages no longer show today's date** at the top (PC and phone): only the counts stay, when there are any.
- **"Helm" in the title bar** uses the app's own type (larger, semibold) instead of the small window-title text.
- **Android: the top bar is on every page**: the menu, the bug button and sync stay at the top of every tool, also Novel
  Reader, Notes, Scratch and the other new pages, and the background fills the screen behind it (Home, General too).
- **Android: the tabs of a tool sit on the left** on every page.
- **Android: Quick Capture has the new look**: the same page as on the PC, with the share sheet and the Quick Settings
  tile where the PC has its shortcut.
- **Android: the menu has no scrollbar.**
- **Show what is redrawn** (General › Help & troubleshooting, or Ctrl+Alt+Shift+R on the PC): flashes what each frame
  draws, with the frame rate, to check that the app stays smooth.

## [0.93.0] - 2026-11-26

Helm becomes a passive app: it shows and keeps your things, and Fairy does the automating through Helm's MCP tools.
The code removed here is kept at tag `archive/helm-ai-2026-11-26`.

### Changed
- **MCP moved into General.** AI agents (Fairy, Claude Code, VS Code, Claude Desktop, any MCP client) and Helm's tools now
  live in **General › MCP** on the PC: the two switches, the tools they reach, how to connect each client, who is connected,
  and the permissions with the activity log. Nothing about the tools changed: same names, same rules, same questions first.
- **An AI agent's question has the new look**: a glass card on top of everything, centred on the screen with your mouse,
  even while Helm is hidden in the tray. It says who asks, what will happen, why Helm asks and exactly what will run;
  Deny is still the default (Enter and Esc deny) and Allow wakes up a moment after it opens.
- **Slack Bot is now Slack Report.** It reads your Slack, sorts it with Claude and keeps what needs you on screen, but it
  never answers by itself. Where you turn Write on, AI agents (Fairy) may post, behind the AI signature and asked first each
  time; the signature now says Fairy.
- **Opening a tool no longer shows black edges.** The page comes into focus over its background (a short blur, no zoom)
  instead of growing from smaller.
- **An AI feature with no model says so at once**, in plain words, instead of pointing to a settings page that is gone.
- **Habits has the new look on the PC and the phone**, one page for both: each habit a glass card with its whole year,
  the ring to mark today, the ones done today folded under them, and the Report tab. Marking a day, the celebration and
  the reason for skipped days open as one sheet (the reason still cannot be skipped). The settings are a sheet behind
  the gear; Home → Utilities opens Habits itself.
- **Missions has the new look on the PC and the phone**, one page for both: a card per mission with the step it is on, the
  mission with its current step and roadmap, Insights (statistics and badges). A new mission or plan, the celebration and
  the settings open as sheets; the settings hold the tool's on/off switch, and on the phone the home-screen widget.
- **Vocabulary has the new look on the PC and the phone**, one page for both: Learn with its answer bar, Words with a
  word's page and tree, Roots, and the sheets for adding words or a text, an analysis, editing and the settings. The
  settings are a sheet behind the gear (with the on/off switch), and Home → Utilities opens Vocabulary itself. The corner
  card on the PC has the new look too (a glass card like the phone's) and works as before: it never takes the keyboard
  except while you type a pinyin, fades at rest, and "Open in Helm" shows the word's whole tree. The card and bubble over
  other apps on the phone work as before.
- **Wallet has the new look on the PC and the phone**, one page for both: the month with quick add and the transactions,
  the Debts, Goals and Insights tabs, and every form (a transaction, a debt, a fund, a savings goal) as one sheet. The
  settings are a sheet behind the gear; Home → Utilities opens Wallet itself. The home-screen widgets, the bank
  notification reading and the "what was it?" notification are as before.
- **Bug reports has the new look on the PC and the phone**, one page for both: the list with its search and filters, the bug
  beside it (below it on a phone) with its replies, pictures and black box, and closing or reopening a bug as a sheet over
  the page. The report form is the same everywhere too: on the PC a card in its small window (Ctrl+Alt+F12, the title
  bar's bug button, the tray), on the phone a full page; the phone's "Shake to report" is a sheet behind the gear.
- **Novel Reader has the new look on the PC and the phone**, one page for both: the library as cards with covers, the
  reader with its player, and the word, sentence, chapters, names and wrong-translation sheets. The settings are a sheet
  behind the gear; Home → Utilities opens Novel Reader itself. Reading, the dictionaries, scraping from the web (PC) and
  Novel Lens (phone) work as before.
- **SSH has the new look on the PC and the phone**, one page for both: the servers as a row of cards, the connect bar, the
  shell and the AI agent tab, the key bar on the phone, the server's menu as a sheet and the settings as a sheet behind the
  gear (the servers, this device's key, trusted keys, the terminal). The terminal is still xterm.js in a web view
  (WebView2 on the PC), now inside the page; it steps aside while a sheet is open. Home → Utilities opens SSH itself.
- **Slack Report has the new look on the PC**: the to-do list as glass cards, what you handled today folded under it, the
  Worth knowing tab, the reply as a sheet and, until Slack is connected, a first-run card with the steps. The settings
  (connection, channels, how it sorts, when it reports, the on/off switch) are a sheet behind the gear; Home → Utilities opens
  Slack Report itself. The list that stays on screen has the new look too (glass cards, the reply box inside it, the
  folded badge) and works as before: on top, never taking the keyboard except while you write a reply.
- **Window Zones has the new look on the PC**: your screens drawn to scale with their zones, a card per zone with its
  windows (show one, take it out), first-run steps while there are no zones, and the zone editor as a sheet over the page.
  The settings (drag key, shortcuts, the on/off switch) are a sheet behind the gear; Home → Utilities opens Window Zones
  itself. The drag overlay is unchanged.
- **Window Zones: Edit on the screens has the new look too.** Each monitor shows its zones at full size on the dark veil;
  the monitor you opened it on has the toolbar card (split, delete, Cancel, Save), the others say where it is. Esc cancels,
  Del deletes the chosen zone, Ctrl+Enter saves, as before.
- **Window Zones: the tabs at the top of a zone have the new look, and a click on a tab brings that window forward.**
  They still never take the keyboard from the window you work in, and stay while the pointer is on them.
- **Vault: the auto-type picker has the new look.** The likely logins come first (marked Match), typing searches them
  all, Up and Down choose, Enter or a click types into the window that was in front, Esc closes; "Offer it in … next time"
  is a switch.
- **The whole PC app is new underneath: one Avalonia app, no WPF left.** The window, the title bar, the menu, the tabs,
  Home, General, Bug reports, the tray menu and every tool are drawn by the same code as on the phone. Helm no longer
  needs the .NET Windows Desktop runtime. Your tabs, the window's place and every setting are kept.
- **The menu starts as a row of icons** and opens on hover; the page you are on is no longer framed or highlighted (the
  tab bar already shows it), only the row under the pointer lights up. The "+" menu on the tab bar has the glass look.
- **Notifications on the PC are a small card in the corner** (8 seconds, a click opens what it is about).
- **An AI agent's MCP question opens at once**, also while Helm starts.
- **Vault's Emergency Kit is saved as a text file** instead of printed; the picture pickers for goals and covers no longer
  offer TIFF.

### Removed
- **What's new** and **Give feedback** in the menu (the release notes stay on GitHub), the **Welcome** page and the hidden
  **Diagnostics** page.
- **The AI page** (Models & keys, Proxy, Features, the Skill Hub card) on the PC and **General › AI features** on the
  phone. What was set there is kept and still used: the keys, the agents, the proxy and VPS, each feature's choice.
- **Ask Helm** on the phone: the card, its Quick Settings tile, widget, edge handle and launcher icon, the text-selection
  entries (Helm: Dịch, Sửa, Viết lại, Kiểm tra tin), and the Nói button of Wallet's "What was it?" notification (it now
  offers three categories). The connector's route that handed Ask Helm's jobs to Fairy Core (`helm/jobs`) went with it.
- **Lumi** in Slack (answers when called, per-conversation models and project folders), Slack's automatic replies and its
  Telegram phone alerts.
- **Weekly Report.**
- **Always On Top**, which had been hidden since an earlier version: its code is gone.
- **Workspace Controller** (Claude Code sessions in VS Code, steered from the phone) and with it Bug reports' "Hand to
  Claude Code" (Copy for Claude Code stays; AI agents still take bugs with the bug_ tools). On its first start Helm takes
  Workspace's hooks out of Claude Code's settings (`~/.claude/settings.json`); nothing else in that file changes. The
  Helm Bridge extension stays in VS Code until you uninstall it.

## [0.92.1] - 2026-11-26

### Fixed
- **Home no longer blinks and slows Helm down.** It rebuilt every card each time sync ran (every few seconds while Workspace is
  busy), so Habits and the other cards flickered and Helm kept a CPU core busy. Home now redraws a card only when what it shows
  changed.
- **Helm Keyboard starts again.** Since 0.86.2 it failed at start ("must run on the 'Helm.Keyboard' thread"), so the EN / VI / 中
  shortcut and the keyboard remembered per app and per web site did nothing.

## [0.92.0] - 2026-11-25

### Changed
- **Wide windows use their width.** Home puts its alerts in columns (and Today's cards in more of them), and the settings pages of
  Helm Keyboard and Quick Capture lay their cards out in columns, instead of one narrow strip in the middle.
- **One slim scrollbar everywhere:** a thin rounded thumb on a see-through track; it no longer widens into a dark bar under the
  pointer.
- The close button on a tab is round, like the tab.

## [0.91.0] - 2026-11-25

### Changed
- **Quick Capture and Helm Keyboard have Helm's new look on PC.** The capture box (Win+Alt+N) is a glass card with the target
  buttons, the text, what will be saved and the keys; Enter, Shift+Enter, Tab, Ctrl+1…9 and Esc work as before. Both tools'
  settings are pages in the same look, the first card being the switch that turns the tool on or off. Quick Capture's settings on
  the phone have the new look too.

### Removed
- **Shortcut Guide (hold Ctrl, Alt or Win to see the shortcuts of the app in front) is gone.** It was used too little to keep.

## [0.90.0] - 2026-11-25

### Changed
- **Notes and Scratch have Helm's new look, on PC and on the phone.** Same flow as before (the wall of cards; a note opens
  over it on PC and in its place on the phone; Scratch keeps selecting, drag to move, paste and drop), now with the search and
  the add buttons on a bar that stays on top, cards that light up, a round-cornered Trash button with a count in the bottom
  right corner, and glass confirmations.
- **Notes and Scratch have no separate settings page any more.** The gear opens the settings as a sheet over the page, and
  its first card is the switch that turns the tool on or off. Home → Utilities opens the tool itself.

### Added
- Search boxes have a clear button and say what was found; an empty Notes or Scratch says how to put something in.
- Scratch on PC has a Files button (before: Ctrl+V or drop only) and a Paste button.
- Right-click (hold, on a phone) a note card: Pin, Copy, Trash or Restore.

## [0.89.0] - 2026-11-25

### Changed
- **Home is now "today", on PC and on the phone.** A greeting, a box to capture a thought (`/t` task, `/n` note, `/v` word),
  what needs you about Helm itself (an update ready, a shortcut taken by another app, sync stuck, a vault that was not
  backed up) and a card for each tool that has something for today. Tracker's tasks due today or overdue and Habits can
  be ticked right there. The lists of shortcuts and Quick access are gone from Home.
- **General is in parts:** Tools (only the switches), Sync, Updates, Appearance & startup, Running in the background, and
  Help & troubleshooting. Each part says how it stands in the list. Connecting sync, unlocking, the recovery key and
  changing the passphrase are shown there too, the same on PC and phone. On the phone, AI features are under Help.
- Adding a device in Sync makes a token for it (copy it once, enter it on the new device).

## [0.88.0] - 2026-11-25

### Changed
- **Vault has the new look and flow, on PC and on the phone.** One page, top to bottom: pick a part (All items, Favorites,
  Logins, 2FA & tokens, Cards, Identities, Notes, Documents, your tags, Trash), search or add, then your items. Each row
  copies the password (or token) with one tap and shows the current two-factor code with its countdown. On a wide screen
  the open item sits beside the list; on a phone it takes the list's place and Back returns. Adding or editing an item,
  the settings and the guide open as sheets over the page.
- **Tracker on the phone now uses the same page as Helm on PC** (lists, quick add, Calendar and Insights, the date picker,
  the settings sheet): the old phone pages are gone, so a change to Tracker is made once.
- **Tracker and Vault have no separate settings page any more.** The gear opens the settings as a sheet over the page;
  Tracker's sheet starts with the switch that turns the tool on or off. Home → Utilities opens the tool itself.
- **Cards in a list now look raised** (a tight shadow, a soft one under the bottom edge and a light top edge) instead of
  leaving a dark band between them; buttons inside a card (first run, edit, proposed steps) fill its width.
- **Scrolling lists fade at the edge** instead of cutting a card in half, and the search bar of the vault stays on top
  while the items slide under it.

### Added
- **Windows Hello, the auto-type shortcut and the vault's other Windows options live in the new settings sheet.** The
  auto-type shortcut is recorded in a new box (click, press the keys, Esc cancels).
- **Android: the Back button closes an open sheet first** (settings, date picker, a question), then an open vault item,
  before it leaves the page. Autofill, the home-screen widget and the notification warning are cards in the sheet.

### Under the hood
- `Helm.Modules.Vault.UI` is the Vault page, written once (Avalonia) and shown by Helm PC and Android; the WPF vault views
  and both Android pages are deleted. Shared styles moved from the Tracker page into the theme. Helm.Gallery shows the
  Vault with a real in-memory vault.

## [0.87.0] - 2026-11-25

### Changed
- **Tracker has a new look and a new flow (PC).** One page, top to bottom: pick a list, add a task (type and press
  Enter; due date, priority and repeat are one click away), do it, and the finished ones fold away under "Done".
  Calendar and Insights are tabs that replace the whole page. A task opens to its steps and actions, with a turning
  arrow, and the first run walks you through three steps.
- **Helm's window has a new background across the whole window**: Helm's graphite with four faint corner glows in the
  colours of the Helm icon, drifting slowly, instead of Windows' translucent Mica. The tab bar is now one soft pill
  with pill tabs, without divider lines.
- **A new date and time picker** (Tracker; the phone's picker too): quick picks (Today, Tomorrow, this weekend, next
  week), a month to tap a day in, time chips and hour/minute fields. A card on PC, a sheet from the bottom on a phone.

### Added
- **Tracker settings open as a sheet over the page** (the gear next to the tabs), with a full list manager: add a list,
  rename it in place, delete it (asked first), plus finished tasks, reminders and export.
- **Confirmations look like the rest of Helm** (a rounded sheet with Cancel and the action) for the Tracker.
- **Motion**: things grow into place when they appear, lists open and close with a turning arrow, task cards light up
  under the pointer.

### Under the hood
- The Tracker page is now written once (Avalonia) and shown inside Helm on PC; the phone will use the same page when it
  moves over. Shared controls (date picker, links, theme) moved to a new Helm.Ui project. Helm.Gallery shows any page
  on its own with fake data and hot reload (scripts/gallery.cmd).
## [0.86.3] - 2026-11-25

### Fixed
- **Keyboard: Vietnamese now types in apps built on the older Windows text input (IMM32)**, such as apps made with
  Avalonia. Letters vanished and Backspace did nothing there: Windows shows these apps to Helm Keyboard through a
  stand-in that keeps only a finished word, and Helm typed straight into it. Helm Keyboard now composes the word there
  (underlined while you type) and hands it over with the space or punctuation that ends it.

## [0.86.2] - 2026-11-25

### Fixed
- **Keyboard: Chinese no longer appears by itself** (bug B1, reopened). Windows opens new windows in the first language
  of its list, so an app or site could start in Chinese with nobody touching a key, and Helm took that for your choice
  and remembered it. Chinese is now remembered only when you pick it with Helm's shortcut; an app or site never seen
  before goes back to English. If Chinese still shows up in the window in front, Helm puts the keyboard back and logs
  "Keyboard jumped to Chinese" with the last injected modifier key, to find what sent it.
- **SSH (PC): the terminal no longer covers the menu** (bug B2). The side menu opens over the page and the terminal
  (a web view) was drawn on top of it; it now steps aside while the menu is open.
- **Vault (phone): fields no longer overlap when editing sideways** (bug B3). A field's type, name and buttons are one
  line and its value takes the full width below.

## [0.86.1] - 2026-11-23

### Fixed
- **Keyboard no longer jumps to Chinese on its own** (bug B1): Windows' own Alt+Shift (next input language) stayed on
  next to Helm's shortcut, so an Alt+Shift slipped in VS Code's, Unity's or Slack's Alt+Shift+… shortcuts switched
  to the Chinese keyboard behind Helm's back — and Helm then remembered Chinese for that app or site. Installing or
  updating Helm Keyboard now turns Alt+Shift off together with Ctrl+Shift (Win+Space still works); removing it gives
  both back. An app or site already remembered as 中 by mistake is fixed by switching it once with Helm's shortcut.

## [0.86.0] - 2026-11-22

### Added
- **Bug reports** (the menu's footer next to What's new on PC, above General in the phone's drawer): report a bug
  from anywhere — Ctrl+Alt+F12, the title bar's bug button or the tray menu on PC; the app bar's bug, a shake or the
  "Report a Helm bug" Quick Settings tile on the phone. Write what happened, say how bad it is and add your own
  pictures (button, Ctrl+V or drop on PC; gallery, camera or a copied picture on the phone). Each report carries
  Helm's **black box**: the 60 seconds before you reported — what you clicked or tapped (also disabled buttons),
  shortcuts, pages, how much you typed (never what), Helm's log with every error's stack, UI freezes and sync —
  frozen as the report opens. A crash keeps its black box, and the next start offers to report it. Bugs sync end to
  end encrypted; close them (fixed, not a bug, duplicate), reopen them with why, add details, answer an agent's
  question, or copy one as Markdown.
- **AI agents fix your bugs** (Helm's MCP): `bugs_list`, `bug_get`, `bug_blackbox`, `bug_images` read a bug with its
  black box and pictures; `bug_claim`, `bug_comment`, `bug_ask`, `bug_resolve`, `bug_release` work on it. An agent
  never closes a bug: it waits for you to check, and Helm asks you once your device runs the version with the fix.
  **Hand to Claude Code** on a bug types the request into a new Claude Code session on your PC through Workspace
  Controller ([docs/bug-fixing.md](docs/bug-fixing.md)).

### Changed
- **Vault, redesigned** (PC and Android):
  - **Sections instead of two tabs:** All items, Favorites, Logins, 2FA & tokens, Cards, Identities, Notes,
    Documents, one per tag, and the Trash, each with its count. On the PC they are a column on the left (icons only
    when the window is narrower, chips above the list when it is narrow); on a phone, a row of chips to swipe.
  - **Three columns on the PC:** sections, the list, and the item you picked (shown, not edited). The list is
    compact: picture or initial, title, username (or what the item is), the current two-factor code with a ring
    counting down, and a star for favorites. The first item is shown as soon as the vault opens.
  - **New and Edit open a pop-up** over the vault (full screen on a phone). New starts with a choice of kind (Login,
    Token, Note, Card, Identity, Document) whose usual fields follow it until you type; Edit can change the kind.
    Closing with something typed asks first.
  - **Lock screen:** Windows Hello (or the fingerprint) is the main button, the error shows under the password, and
    "Forgot it? Use the recovery key" replaces the checkbox.
  - **At a glance:** "Unlocked · locks in 4:52" next to the title, and how the backup is doing ("Backed up 3 days ago
    · OneDrive · verified") under the sections.
  - Search looks in the section shown; when nothing matches there, one tap searches every item.

### Security
- **Vault**: a vault password typed with "show password" on the lock screen stayed in the box, readable, after
  unlocking: the next time the vault locked, the lock screen showed it again. The box now empties (and hides) as soon
  as the password is used, when the vault locks, and whenever the Vault page or its settings page is left, Helm goes
  to the tray or its window is minimized. Passwords typed but not used are forgotten the same way, and secrets shown
  with the eye on items are hidden again.
- **Vault**: a vault password that today's strength check would refuse (vaults made before it existed) is pointed out
  after unlocking with it, with a way to change it: whoever copies a backup folder or the device's data can guess it
  offline, with no limit, so it is the only lock there.

### Fixed
- **Vault**: Unlock with nothing typed says "Type the vault password." instead of a technical error, and does not
  count as a wrong password.

## [0.85.2] - 2026-11-20

### Added
- **helm-connector in every release**: `helm-connector-linux-x64` and its SHA-256 are attached to each release, so a
  home server can update its connector by itself, checking the hash first.

## [0.85.1] - 2026-11-20

### Fixed
- **Tracker**: tasks no longer show an empty "Proposed steps" box under every one of them, looking as if it were
  loading forever, with Cancel, Try again, Undo and Done at once. The box shows only under the task you asked to
  split into steps.

## [0.85.0] - 2026-11-20

### Added
- **helm-connector for Linux** (preview): Helm's data on your own home server. It keeps the tools you choose in sync
  (by default AI, Wallet, Tracker and Habits; Notes, Missions and Vocabulary on request, Vault never) and offers
  their tools over MCP to the server's own assistant. Deleting or replacing your data from there (a note to the
  trash, a mission replanned) only happens after you say yes to what the assistant tells you it will do. It stops
  syncing by itself if it ever pushes far more than usual, never decides held mass deletions, and can alert a
  Healthchecks URL for both. Built with `dotnet publish src/Helm.Connector -r linux-x64 -c Release`.
- **Add a device with a code** (General → Sync → Devices): a new device that shows an 18-digit pairing code (such as
  `helm-connector sync pair`) joins your sync account when you type that code on a PC where sync is unlocked and
  approve its name. Nobody types the passphrase on the new device; the sync server only passes on a sealed package
  it cannot open, and the code works once, for 5 minutes. The new device cannot add or remove devices.

### Fixed
- helm-connector: the first sync after `sync unlock` brought down every tool's data before the box's allowlist took
  effect. It now syncs the chosen tools only, from the first sync on.
- MCP clients see which of Helm's tools delete or replace data (moving a note to the trash, replanning a mission).

## [0.84.0] - 2026-11-19

### Fixed
- **Android: Novel Lens is hidden until you use it, so banking apps stop warning that Helm “may carry malware”**
  (Techcombank did, even with every permission off). They flag sideloaded apps that have an accessibility service
  at all, switched on or not. Novel Reader settings → Novel Lens → *Turn on Novel Lens* lists it again in
  Accessibility settings; *Turn off Novel Lens* hides it again (do that before opening a banking app). If Novel Lens
  was switched on before this update, it stays on.

## [0.83.0] - 2026-11-04

### Added
- **Wallet: savings goals.** Add something you want to buy (a mini PC), its price and a photo, and set small amounts
  aside whenever you can. The money leaves your balance at once but is not spending: it is in no spending figure and
  no fund, and Give up brings it all back (with Undo). The photo lights up from the bottom as you save; at 100% it is
  fully lit, and “I bought it” writes the purchase as one spending at its real price (a cheaper one leaves the rest
  in your balance). On the PC and the phone: Wallet → Goals.
- A **Goal** home-screen widget on the phone: the goal's photo lit up to how far you are; wider, the money and
  “+ Set aside” too. A tap opens the goal to set money aside.
- Ask Helm and AI agents see your goals and set money aside for you (“để dành 200k cho Mini PC”).

### Changed
- The Wallet widget's balance leaves out what is set aside for goals.

### Fixed
- Android: scrolling the menu no longer shows a tool's "Open in its own window" sheet; only holding a row still
  does.

## [0.82.0] - 2026-11-04

### Added
- Ask Helm (phone): a new model sheet. **Auto** tries the agents on your PCs in their order (free), then the API.
  Or pick one agent on a PC and one of its models ("PC · Grok 5"), or one API model ("API · Opus 4.8"). Each agent
  and each family of models (Claude Opus, Sonnet, Haiku, Fable, Grok) opens to its versions, with a rough price per
  question on the API. The card says who answered: the agent and its model on which PC, or the API model.
- An effort slider in the sheet, like VS Code's: Low, Medium, High, XHigh, Max. Levels a model does not take are
  dimmed, and the knob stops at the nearest one it takes. AI → Features on the PC offers the same five levels.

### Fixed
- Ask Helm: a Claude model picked on the phone could be answered by Grok on the PC (the first agent ready took
  every turn, on its own model). An agent picked by name now takes the turn or says why it cannot; it never hands it
  to another agent or to the API. An API model picked skips the PC.
- A test of Slack Bot's to-do list no longer fails on a slow CI runner.

## [0.81.0] - 2026-11-03

### Added
- **Notes: find a note by what it is about,** not only by its words (“lỗi server hôm trước” finds the note about the
  VPS going down). Download the search model once (130 MB) in Notes' settings → Search by meaning; it runs on your
  PC and your phone, offline, and nothing of your notes leaves the device for it.
- Notes: AI agents and Ask Helm find notes by meaning too, where the search model is downloaded.
- **Ask Helm: a photo (receipt, transfer, whiteboard) is now read by an agent on your Helm PC first, for free**
  (Codex, Claude Code or Grok); the API reads it only when no PC agent can. The card says where it ran.
- The photo goes to the PC end-to-end encrypted and is deleted from your phone, the PC (the agent's session too)
  and the sync server once the turn is over. A PC that cannot fetch the photo hands the turn back at once.

### Changed
- Ask Helm sends about a third fewer tokens per call on the API and half on a PC's agent: shorter tool texts and
  instructions, and only what the model needs of each result.
- Ask Helm gets the PC's agent ready as soon as the card opens, so the first answer comes sooner (Claude Code,
  Codex, Grok).
- Ask Helm shows the answer as it is written when it runs on the API key (Claude, Grok).
- Requests between the phone and the PC go through Helm Sync faster.
- Grok agent jobs keep one Grok session per conversation instead of starting Grok for every call: about 0.3–0.4 s
  faster per call, still with none of Grok's own tools.

### Fixed
- Ask Helm on Claude no longer fails when a later question needs other tools; long conversations carry a short
  recap instead of their whole history.
- Grok agent calls run headless recorded 0 input tokens in AI usage.

## [0.80.0] - 2026-11-03

### Added
- **Your PC sends you briefs on its own, on its AI agents at no API cost:** a morning brief (07:00), an evening
  review (21:30) and a weekly and monthly spending digest. They arrive as a phone notification and a tray balloon,
  and Ask Helm reads them out (“bản tin sáng nay nói gì?”). Optional jobs, off by default: habit coaching from your
  skip reasons, reminders of important days (birthdays, lunar giỗ, inspections, renewals) with gift or wish ideas,
  titles and tags for new untitled notes (undoable), and Scratch tidy-up suggestions. Turn them on or change times
  through Ask Helm; Ask Helm also remembers a day for you (“nhớ giúp anh giỗ ông ngày 10 tháng 7 âm”), kept in the
  note “Ngày quan trọng”.
- **Select text in any app → Helm, Helm: Dịch, Helm: Sửa, Helm: Viết lại** (Android): translate, fix, rewrite
  politely, summarize, or explain a comment and draft a reply in its language; put the result back in place, copy
  or share it.
- **Ask Helm does more:**
  - “Đường tới …” opens directions in Maps; “mở Grab” opens an app (asks when several fit).
  - “Ăn lẩu 1tr2 chia 4, Nam với Tú chưa trả” saves your share and each person's debt, each with Undo.
  - “Nhắc Nam trả 200k” writes a polite reminder from the debt book and opens the share sheet.
  - Monthly bills (electricity, internet, rent): “đóng tiền điện rồi 450k” saves it and marks the month paid; the
    Tracker reminder lists bills coming due.
  - A mission in one sentence (“Đỗ Aptis B1 ngày 15/11”); complete or tick its steps with Undo.
  - Quick ideas become notes tagged #idea and the project's tag; notes are found by meaning, not only exact words.
  - “gửi cho Claude Code ở Helm: …” types the request into that session on the PC.
  - “biến ghi chú … thành task trong list …” and “chia task … thành bước nhỏ” add the tasks or the steps you keep,
    with Undo; a dictated note gets punctuation, paragraphs and a title.
- **Wallet files a new payment from your own history without AI;** when unsure, a PC agent suggests one of your
  categories or a new one, shown first on “What was it?” (a new category is created only when you tap “+ Name”).
  “What was it?” also has **Say it**: tell Ask Helm what the payment was (“ăn trưa với Nam”) and it fills in the
  category and description, with Undo. Wallet → Troubleshooting: **Read with AI** on a bank notification Helm could
  not read finds the transaction in it, checked against the text, with Undo.
- **Vocabulary (Android): a word you add is analysed at once** on the phone (a PC agent first, else the API), the
  same way the PC does it.
- **Your own prompts from the Skill Hub:** save a prompt named `helm-ask-helm` and Helm uses it for Ask Helm within
  15 minutes, on the PC and the phone; archive it to go back to the built-in prompt.
- **Photo to data in Ask Helm:** a camera button beside the mic. Snap or pick a receipt, a transfer screenshot or a
  whiteboard, add a sentence if you like (“chia đôi với Nam”), and Helm saves the transaction, debt, note or tasks at
  once, with Undo. Photos are read through the API, are not kept, and go to Sonnet when the picked model cannot read
  them.
- **More ways to open Ask Helm** (Android, Quick Capture › Ways to open): a thin handle on the screen's edge (drag it
  inward or tap it; side, height and position are yours, and it hides over full-screen apps and games), a 4×1
  home-screen widget (type, photo, speak), and a separate “Ask Helm” app icon that opens the card over whatever is on
  screen, already listening (RedMagic's Game Space slider can open it).
- **AI → Features** (new tab on the PC) and **General › AI features** on the phone: every AI feature in one place,
  On request and Automatic, each with its icon: on or off, where it runs, model, effort (Claude only), daily API cap
  and what it may cost, with today's runs and the PCs whose agents are online on top. Automatic features start on
  “Agents only”, so they never spend on the API unless you change that. Your Skill Hub connection (for your own
  prompts) is set up there too.
- **Ask Helm can search the web:** weather, exchange rates, gold prices, news. Turn on “Web search” in AI features
  (off by default, on the API, about $0.01 a search, its own daily cap). “Kiểm tra tin này: …” or **Helm: Kiểm tra
  tin** in the text selection menu checks a doubtful post and says how trustworthy it is, naming its sources.
- **Tracker: Split into steps** on a task: AI proposes the steps under it, you edit and untick them, and the ones you
  keep become its checklist, with due dates spread before the task's own. Undo takes them back.
- **Notes: Make tasks** in the note's toolbar and menu: AI lists the note's tasks with due dates, you add them to one
  list, their lines get a “→ Tracker” tag (“→ Tracker ✓” once done), and the panel names the lines it skipped.
- **Novel Reader: hold a word to have its whole sentence explained** in a sheet: pinyin, meaning, grammar and a
  natural translation, a speaker that reads the sentence, and the sentence's words to add to Vocabulary in one tap,
  with Hoàn tác.
- **Wallet: Bills:** your monthly bills with this month paid or not; add, edit or delete them, and “Paid” saves the
  payment, with Undo.
- **Ask Helm's card shows today's brief:** a chip at the top reopens the morning brief or evening review; “Hôm qua”
  shows yesterday's.

### Changed
- **The model choice updates by itself:** each key's models are re-checked daily, only chat models are listed, and a
  model the provider retires is replaced by its default.
- Wallet's “What was it?” shows **Nói** and the two most likely categories; on the PC, “To categorize” shows the AI's
  suggestion first, and a new category it suggests is created only when you click “+ Name”.
- **Codex agent: one Codex process per conversation**, so replies after the first come faster, and each call sends far
  less of Codex's own prompt. Grok skips its update check, telemetry and its own title and summary calls each turn.
- AI → Models & keys says when the model lists were last updated.
- Novel Reader: a long press no longer says the word; use the speaker in the sentence sheet. A tap still opens the
  word.

### Fixed
- Wallet's “went out without a notification” reminder never showed.
- With two Helm PCs online, an Ask Helm conversation stays on the PC that took its first turn, and Undo goes to the PC
  that made the record.
- Undo no longer says “Đã hoàn tác” when the record was already gone or not synced yet; the card says why.
- Marking a task done that was already done no longer offers an Undo that would reopen it.
- Ask Helm reaches habits after an earlier money request (“phở 45k”, then “anh đi gym rồi”), and “uống đủ nước rồi”
  or “ăn sáng rồi” can check a habit; amounts like 1tr2 are understood.
- A model with no known price now counts against the daily API limit.
- A Helm PC runs only Ask Helm's own tools for a request from another device.
- Renaming, reordering or turning on an agent on the PC no longer stops turns in progress.
- An old Grok management key kept on the PC no longer overwrites a newer one saved on another device.
- Overlapping waits for the PC no longer close the phone's live sync channel too early.
- A failed agent turn on the PC no longer loses what you said or the results of tools Helm already ran, and a Claude
  Code process that closed between turns is restarted with the whole conversation.
- The VPS's jobs no longer wait behind one another on the PC.

## [0.79.0] - 2026-11-03

### Added
- **Ask Helm on the phone (preview).** A new Quick Settings tile, **Ask Helm**, opens a card over whatever app is
  open and listens at once (Vietnamese): the words show as you speak, and it sends them by itself when you stop (or
  type instead). Say “trưa nay ăn phở 45 nghìn”, “Nam mượn anh 200k”, “mai 9 giờ nhắc anh gọi khách”, “tháng này
  anh tiêu bao nhiêu?”, “6 rưỡi sáng mai gọi anh dậy”. What it adds is saved at once and listed with **Hoàn tác**
  (Undo); only a change Helm cannot take back asks first. A question back (“bao nhiêu tiền?”) listens for the answer.
  The model is picked right in the card (Claude Haiku, Sonnet… or Grok, from the keys on the AI page). It uses
  Helm's own tools (Wallet, Tracker, Notes, Habits, Missions, Vocabulary) plus the phone's alarm, timer, calendar
  and clipboard. It needs the microphone once, and Quick Capture turned on.
- **AI → Proxy: your own agents first, the API last.** Add the agents this PC runs for Helm, **Codex**, **Claude
  Code** or **Grok** (Grok Build, on a SuperGrok or X Premium+ plan), as many as you like and in the order you want;
  each signs in to its own account in a terminal Helm opens (apart from the ones you use yourself) and turns green
  by itself once signed in. An AI request
  goes to them first (on their plan, no cost per call), also from the phone through Helm Sync, end-to-end
  encrypted; only when no agent takes it within a few seconds does it go to the API with the model picked in the
  card. A turn an agent has taken never runs twice. Helm runs its own tools for the agent (no MCP, so no consent
  dialog for a request from your own phone). The agents take jobs as soon as Helm starts, with or without the page
  open. The card says where it ran (“Codex trên PC-… · miễn phí” or “Haiku 5.5 qua API”), and every call goes in a
  synced cost book with what the agents saved.
- **AI → Proxy → Your VPS: your agents serve your own VPS.** Give this PC your VPS's worker address and token and
  turn it on: the services on your VPS send AI jobs (text only, no Helm tools) to this PC's agents over an encrypted
  WebSocket, two at a time, and it connects again by itself after a drop. The token stays on this PC, encrypted.
- **Wallet for AI agents:** `wallet_add_transaction` (money spent or in, typed by hand, with its category) and
  `wallet_summary` (what was spent and received over some days, by category).

### Changed
- **Windows: the menu no longer moves under the mouse.** The collapsed menu shows every tool's own icon, with a short
  line between groups; opening it only adds the names (group names where the lines were), so the tool you pointed at
  stays under the mouse. The background and shadow now close with the menu instead of vanishing first, it opens fast
  and settles, and the narrow strip has no scroll bar (the wheel still scrolls; the bottom fades while more is below).
  Groups no longer fold.
- **Android: the menu looks like the Windows one.** Same small group names, 48 dp rows, and a mark on the page you
  are on. It slides in whole over a dimmed page; tap the page to close it.
- **Android: no more tabs.** The tab count button and the Open tabs list are gone, since the menu already goes
  straight to a page that is open. Helm keeps the page you are on and the two before it ready, and lets go of older
  ones (all but the shown one when the phone is low on memory); opened again, a page scrolls back to where it was.
  Hold a tool in the menu to open it in a window of its own (beside Helm in split screen).
- **Android: a widget or notification opens its page at once.** Tapping Wallet's notification (or a Tracker widget, a
  reminder, a word card…) while Helm was closed no longer shows the last page first and then switches.
- **Ask Helm answers a recording in one call:** “phở 45k” is saved and listed with Undo without a second call to say
  so: about half the time (4–5 s on Grok, sooner on Claude Code) and one call fewer on the API.
- **Ask Helm sends only the tools a request needs:** “phở 45k” carries the Wallet's 4 tools, not all 19 (about 60%
  fewer tokens a call, on the API and on your agents); a later turn adds only the tools it needs.
- **The Grok management key now syncs** (end-to-end encrypted, like the API keys), so the phone and every PC show the
  prepaid balance. A key kept on one PC by v0.78.0 moves to sync when the new Helm starts there.
- **AI agents' tools that add or tick something can be undone** (a transaction, a debt entry, a task, a note, a
  habit's day, words to learn): Ask Helm uses it for Undo; the MCP tools themselves behave as before.

## [0.78.0] - 2026-11-03

### Added
- **AI page: your AI providers' keys in one place.** The AI & MCP page is now **AI**, with two parts. **Models &
  keys** lists each provider Helm knows, Claude and Grok for now, with its keys. **Test and save** asks the provider
  about a key before keeping it (a rejected key is not saved); each key then shows a coloured dot and its state in
  words, the models it may use and, for Grok, its name in the xAI Console. Test again, rename, star the default or
  remove any key. Keys sync end-to-end encrypted, so the phone gets them too, and are never shown again. Grok also
  shows the team's **prepaid balance** once you add a management key, which stays on that PC only (it can buy
  credit). Claude's API tells no balance, so the page shows none. Step-by-step **How to get a Claude / Grok API key**
  sit on the page ([docs/ai-keys.md](docs/ai-keys.md)). **Agents & MCP** is the former page, unchanged.

### Changed
- **Vocabulary: see how far the analysis got.** While Claude Code works, the Analysis chip counts its steps
  (“Analyzing · step 7”, the step it is on as its tooltip), and a pasted text waiting for its words shows the run’s
  step and its last few lines instead of “Waiting for Claude Code”, with **See all steps** opening the Activity log.
- **Slack Bot: one card per thread.** Messages still to do in the same thread (or the same DM) share one card on the
  overlay and the Slack Bot page: Claude's line for the newest, “3 messages in this thread”, and the messages under
  it (with who wrote each when several did). Done, Only know and Needs me act on the whole card; Open goes to the
  newest message; a new message in the thread still alerts you.

## [0.77.0] - 2026-11-03

### Added
- **Slack Bot: a Claude model and effort per conversation.** Settings → Channels and DMs: the **AI** button on a
  conversation picks its model (Opus, Fable, Sonnet, Haiku) and effort (Low to Max), as Claude Code in VS Code does;
  Lumi's answers and replies there use them. The defaults sit under Sorting (Claude model, and a new Effort).
- **Slack Bot: switch Lumi's model from Slack.** Write “@lumi model fable”, “@lumi dùng opus effort cao” or
  “@lumi model mặc định” and that conversation switches at once; “@lumi đang dùng model gì?” tells. Only your own
  messages do this.

### Changed
- **Slack Bot: Lumi is a real assistant.** General questions (what to eat for lunch, how something works, ideas,
  small talk) get a real, friendly answer instead of “the conversation does not say”. About you, your work, plans or
  decisions Lumi still only says what the conversation shows, and never promises anything for you.
- **Vocabulary (PC) looks like its design.** Every screen was redrawn to the approved canvas: the word page puts the
  word, its traditional form, its reading and Hán Việt on one line; Listen and YouGlish are quiet buttons beside Edit;
  “To remember it” sits in a blue box (also on the Learn card and the pop-up’s Full details); the tree’s lines turn
  down at their ends; the Words list, Roots, a family, root practice and every dialog take the design’s sizes, colours
  and wording. The Roots tab shows its count. At 1060 px the Learn card keeps its side panel and the page fits.
- **Vocabulary on the phone looks like its design too.** The pages, sheets, settings and the card over other apps were
  redrawn from the approved canvas, with its own line icons, sizes and colours.
- **Vocabulary: "To remember it" stands out.** The story that ties a word's parts to its meaning sits in a highlighted
  box on the card's answer, on the word's page and in the pop-up's Full details, like the pinyin hook.
- **Vocabulary: Delete… asks in the page**, with what goes and what stays, instead of a system box.
- **Vocabulary: your tags are chips in Edit**, ✕ takes one off, Enter adds the one typed.

## [0.76.0] - 2026-11-03

### Added
- **Habits (PC and Android): a streak reminder in the evening.** From 21:00 (Settings → Habits → Streak reminder,
  with its own switch and hour), one notification names the habits whose streak of two days or more is not done yet
  today: “Read: 5-day streak”. Nothing comes once they are done, and a habit to quit is never named. Remind me now
  tries both reminders.
- **Habits: today at a glance.** The Habits tab opens with “2 of 5 habits done today”, a progress bar and what is
  left; a card whose streak waits for today carries an amber “5 days in a row: do it today to keep the chain”.
- **Slack Bot: give Lumi a task.** When you call Lumi yourself (“@lumi làm file pitching, dự án GameStudio”), Lumi works
  in the folders you point at (a full path such as D:\Work\Pitch, quoted when it has spaces, or a project’s name from
  C:\Project; several at once) or else the ones set for that conversation: it reads, creates and edits
  files there (no commands, never .env or keys), then reports what it did and which files. When others call Lumi, it
  only reads the projects set for that conversation, with their git history (Helm reads git itself), to say how they
  are going.
- **Slack Bot: several projects per conversation.** Settings → Channels and DMs: Add folder… (several at once), ✕ to
  remove one. The folder set the old way is kept.
- **Slack Bot: Lumi says it is on it.** The moment someone calls Lumi, a line “Lumi đã nhận câu hỏi, đang tìm câu trả
  lời… ⏳” goes into the thread, so everyone sees the question is being handled; it is taken away once the answer is in.

### Changed
- **Helm Keyboard: w on its own is a w.** A w with no vowel before it is no longer turned into ư (“tw” stays “tw”); type
  uw for ư.

### Fixed
- Slack Bot: “@lumi …” sent from Helm’s reply box got no answer. Slack marks what an app sends as a bot’s message, so
  Lumi took your call for one; now only Slack Bot’s own posts are left out. When you call Lumi yourself you always get
  a word back (never silence), and every call’s outcome is logged.
- Habits on the phone: the skipped-habit and streak reminders are separate notifications, so one never replaces the
  other; the 25 / 50 / 75 / 100 % buttons are full-size touch targets, and “I did it, I just forgot to tick it” has
  its check mark as on the PC.

## [0.75.0] - 2026-11-02

### Added
- **Helm Keyboard: the shortcut switches the computer you control.** In a Chrome Remote Desktop session (in any
  browser), Remote Desktop, UltraViewer, TeamViewer, AnyDesk, RustDesk, Parsec or VNC Viewer, left Ctrl+Shift (or
  right Ctrl) no longer switches this computer: it goes on to the other one, whose Helm switches its keyboard and shows
  EN / VI / 中 there. This computer stays on English in those windows, so its own input method (Sogou) never takes the
  letters first, and they are not remembered as a keyboard of their own. Settings → Keyboard → **Leave the shortcut to
  a computer you control** turns it off. A shortcut of your own (like Ctrl+Alt+K) cannot reach the other computer.

## [0.74.1] - 2026-11-02

### Fixed
- **Helm Keyboard: letters reach web pages that have no text box while Vietnamese is on.** Chrome Remote Desktop got
  none of them, so nothing reached the other computer; web shortcuts (YouTube's j/k/l…) and games lost them too.
  Helm Keyboard now leaves keys to the app wherever the app says nothing is typed through an input method: a page
  with no text box, and password boxes (which now take the keys as they are, like with other input methods).

## [0.74.0] - 2026-11-02

### Added
- **Vocabulary: learn words from a text.** **Add text** (header button, Ctrl+Shift+N; on the phone the document button)
  takes an article or song lyrics with where it comes from. Claude Code reads it, turns Chinese into simplified
  characters, skips words you already have and proposes the words worth learning, each with its pinyin, meaning, the
  line it comes from and why. You tick the ones to keep (words you already have stay dimmed) and press **Add N words**;
  only those are analyzed, and each word keeps its line (“From the text: …”) on its page. AI agents use
  `vocab_pending_texts` and `vocab_propose_words`.
- **Vocabulary (PC): follow Claude Code as it works.** Analysis → Activity lists every step of the run in progress
  (and keeps the last one): which words it reads, the parts it looks up, the analyses it saves and the ones it has to
  fix, what Claude says between steps, and how long the run took, each with its time. The box under Stop counts the
  steps; Copy log puts it all on the clipboard.
- **Vocabulary (PC): choose the Claude model that breaks words down.** Settings → Vocabulary → Claude model: Sonnet
  (the new default), Haiku, Opus or Claude Code's own default. Analyses, help with hard words, pinyin hooks and
  suggested words used to run on Claude Code's default, often a bigger model than the job needs.
- **Vocabulary (PC): the Learn tab's Today, Cards and Keys fold away** with a click on their title, and stay so;
  folded, Today keeps "9 due · 2 new" in its title. Keys starts folded.

### Fixed
- **Vocabulary (PC): the pop-up card looks like the rest of the redesign.** What the card asks sits in its header,
  "Show meaning" is centred, the answer reads top-down (reading, meaning, parts, the pinyin hook) and scrolls while the
  answer buttons stay put; how the parts make the meaning moved into Full details.
- **Vocabulary on the phone: laid out as designed.** The pinyin card is compact (the word, the box, then "No tones is
  fine"), the answer buttons fit the screen ("Forgot meaning" / "Knew meaning"), and the Words list, a word's page,
  Roots, the sheets, the settings page and the card over other apps follow the design; deleting a word asks in a
  bottom sheet. The Analysis sheet lists every word that waits, not only the newest.
- **Wallet on the phone: closer to the design.** Money · Debts is one switch, the month shows short amounts ("5.35M
  ₫") with one line under them, fund tiles and jars have their designed size, and a transaction's time and bank no
  longer run under its amount; "To categorize" is no longer see-through in light mode.
- **Vocabulary (PC): the Learn tab fits a narrower window.** Below about 1060 px the side panel folds into one line
  above the card, and how a word is built goes above what helps instead of being cut off beside it.
- **Vocabulary: Helm's agent and an AI agent no longer work on the same words.** Words an AI agent over MCP adds or
  reads are left to it for 10 minutes (Helm's own run, which started 20 seconds after new words arrive, used to pay
  for the same analysis), the Analysis chip says "AI agent working…", and a batch save keeps a word that is already
  analyzed as it is.

## [0.73.1] - 2026-11-02

### Added
- **Slack Bot: Lumi looks into the project before answering.** Give a conversation where Write is on its project
  folder (Channels and DMs → Project Lumi may read). Before replying for you, or when someone calls Lumi there, Claude
  Code looks into the question in that folder (read only: Read, Grep, Glob; no commands, no edits, no web; nothing
  outside the folder; never .env files, keys or keystores) and answers with what it found, as a possibility you will
  confirm, or says it could not find it and you will answer. An answer that looks like it holds a key, a token or a
  password is never sent.

## [0.73.0] - 2026-11-02

### Added
- **Helm Keyboard: every web site keeps its own keyboard.** A browser is one program for all its tabs, so until now
  one site's keyboard was given to every site in that browser — and a sign-in pop-up or a file dialog could pull the
  keyboard you were typing in back to English. Now each web site is remembered on its own (by its domain, read from the
  address bar): Facebook keeps Vietnamese and Bilibili keeps Chinese in the one browser, and switching tabs switches the
  keyboard with them. A page you have not set yet, and a browser window with no page of its own, keep the keyboard you
  have now — nothing is forced, and a site is pinned only once you set it by hand with the shortcut. Every other app is
  remembered by name as before. The Forget list shows your sites with a globe, next to your apps.
- **Weekly Report (PC): your week, written up for your manager.** Press Find my work: it lists the projects you
  committed to that week (every repository under the folders you choose, all branches, only your commits) and the
  Slack conversations you wrote in (through Slack Bot), each with its commits, days and estimated hours. Tick what goes
  in, add what to stress, and Claude Code writes a short report in Vietnamese: achievements first, about how many hours
  per project (estimated from your activity), what you coordinated on Slack. Ask for changes ("shorter", "build work
  first") as many times as you like, go back to an earlier version, edit by hand, then Copy; copied reports are kept
  on this PC, encrypted. Claude only reads what Helm found, with no tools.
- **Slack Bot: call Lumi on Slack.** Write "lumi, …" or "@lumi …" in a thread or a conversation, and Lumi answers
  in the thread from that conversation only (the thread, or the conversation's latest messages), behind the AI
  signature, tagging whoever asked so they are told (Lumi's replies for you tag the person too). You may call Lumi
  anywhere; others only where Write is on. It never brings in another channel or DM, never
  pings anyone or adds links the conversation did not have, and never promises or decides for you when someone else
  asks; a message that only mentions Lumi gets nothing; each call is answered once, never a stale one, at most 20 an
  hour. "Answer when someone calls Lumi" turns it off.
- **Slack Bot: answer from the list.** Reply on a message opens a box under the list on screen (and on the Slack Bot
  page): write your answer, Enter sends it to Slack as you (no AI signature; in the message's thread in a channel),
  and the message leaves the list. The list takes the keyboard only while you write and gives it back after. A reply in
  a thread now also answers the message that started the thread.
- **Slack Bot: news on your phone while you are away from the PC.** Through your own Telegram bot (made with
  @BotFather in a minute; Helm sends to it straight from the PC), Slack Bot tells you when Lumi replied for you and,
  with the hourly reminders, what still waits; every new to-do too if you want. It sends only while nobody touched the
  keyboard or mouse for a few minutes (you choose), and only who wrote, where, Claude's one line and a link to open it
  in Slack, never the message itself. The bot's token stays on this PC, encrypted.

### Fixed
- **Slack Bot: catching up is quick, and the lists stop jumping.** After Helm was off it reads the conversations active
  in the last 30 days first and is ready at once; DMs nobody wrote in for a month, and DMs with people who left, are no
  longer read back every time (a workspace keeps hundreds; they still arrive live while Helm runs, and "Catch up on
  quiet DMs" reads them again). The to-do, worth-knowing and handled lists now change row by row, keeping their place
  and folds, and follow a catch-up every few seconds instead of redrawing all the time.
- **Slack Bot: only what calls you is on your list.** In channels and threads, a request that does not tag you (for
  example in a thread you only follow) is no longer put on your to-do list, even when Claude reads it as a request; it
  goes to the worth-knowing report. DMs, your tags and your own threads are as before, and "Needs me" still puts any
  message on the list.
- **Slack Bot: a tag is never lost, and what waits is brought back.** A message that tags you is kept even from a
  channel you turned off (only that message; nothing else is read there, and Slack Bot never writes there), and your
  answer there takes it off the list. A message still to do after an hour shows "Waiting 2 h", and the list comes back
  (unfolded, lit up, with the sound when on) every hour while something waits; "Remind me of what still waits" sets how
  often, or never.

## [0.72.0] - 2026-11-02

### Added
- **Slack Bot (PC): never miss what needs you in Slack.** Slack Bot reads your workspace as you, through a Slack app
  you make in a minute from the manifest on its settings page (Socket Mode: Helm connects out, nothing listens on your
  PC). Each conversation has two switches, Read and Write (both off: not read at all). DMs are read unless you turn them
  off; channels stay off until you turn them on. Claude Code sorts each message: to do, worth knowing or not for you, with one line in
  Vietnamese. DMs, mentions and replies in your threads are sorted within seconds, channels as often as you set (in
  seconds; every 30 minutes to start with). What needs you stays in a small see-through list on top of your apps (it
  never takes the keyboard; solid under the mouse; drag it anywhere, fold it into a badge) until you reply in Slack,
  react with an emoji or press Done. What is worth knowing waits for the report times you set (12:00 and 17:00 to start
  with) and shows up together, grouped by channel. Where you allow it, a message you have not answered within a few
  minutes gets a short reply Claude writes from that one message only, with a small grey AI signature line under it
  (an emoji of your choice, such as your own :lumi:, and "Lumi · trợ lý AI của …"), so nobody takes it for yours;
  it never promises, approves or decides for you, cannot ping anyone or post links, comes once per DM or thread every 4 hours, and the message stays on your list until you answer
  it yourself. While Helm was off it catches up on what came meanwhile, and every 10 minutes it reads your recent DMs,
  mentions and threads again in case Slack's live connection missed one. Claude reads the messages with no tools at all
  (no files, no web, no MCP), and a reply is written seeing nothing but the message it answers; "Only worth knowing" and
  "Needs me" teach it what matters to you. AI agents can use it over MCP: list the conversations you turned on, read
  them, post a report where you allow writing (always asked first with the exact text, behind the AI signature, never
  pinging a whole channel), and, when you ask, wait for the team's replies in that thread to rework the task. Messages and tokens stay on this PC, encrypted for your Windows user, and are
  never synced.
- **Wallet: funds.** A fund holds an amount every month (or for one month only) and owns categories; what you spend
  in them comes off it. Each fund shows what it held (with money moved in and the leftover carried over), what was
  spent and what is left, and whether it is on track, running low, used up or over, with the day it runs out at this
  month's pace. Funds are drawn as honey pots whose level drops as you spend; a fund can cover another's overspend,
  and "Outside funds" shows what no fund holds. On the phone a fund that runs low, is used up or goes over sends one
  notification per level and month (a switch in Wallet's settings turns them off), and a new Funds widget shows the
  month's pots, the ones in trouble first.
- **Vocabulary: see-through pop-up cards.** The word card over other apps (PC and phone) is see-through at rest, so
  the app below stays readable, and turns solid while you use it. Settings → Card opacity (40–100 %, 85 % by default).

### Changed
- **Wallet: dialogs instead of fold-outs.** Every add, edit and delete opens a dialog on the PC and a bottom sheet on
  the phone, and goes back to the one it came from; the transactions waiting for a category moved behind a "To
  categorize (n)" button, and a short notice says what happened ("Added 35,000 đ · Eating: 841,000 đ left").
- **Helm Keyboard's icon is a plain keyboard**, the same size and weight as the other tools' icons.
- **Vocabulary: a new look, the same on the PC and the phone.** Three tabs, Learn · Words · Roots, with their counts;
  adding words is a dialog (Ctrl+N on the PC, + on the phone) with the words added lately, and what waits for Claude
  Code sits behind one chip in the header ("3 waiting for analysis"). The Learn card says what it asks ("Word →
  meaning", "Type its pinyin"), its answer buttons stay in reach and say when the word comes back ("again in 10
  minutes", "next in 8 days"), and a side panel shows today's numbers. The Words list filters with chips that count
  their words (Due now, New, Often forgotten, Pinyin slips, levels, tags) and shows how well each word is known as
  eight dots. Editing, asking for a new analysis and deleting open a dialog on the PC and a bottom sheet on the phone;
  a word's other actions sit in a ⋯ menu. On the phone, how a word is built reads top-down as an outline, so nothing
  scrolls sideways.
- **Vocabulary: a wrong pinyin is no longer a forgotten word.** On a Chinese card the pinyin you type is checked by
  itself, and the buttons ask only about the meaning ("Forgot the meaning" / "Knew the meaning"). Knowing the meaning
  but typing the pinyin wrong is a pinyin slip: the word keeps its level, comes back tomorrow, and does not count
  towards "often forgotten", so Claude Code no longer rewrites its analysis or its story. After 3 slips it writes only
  a way to remember the reading (the sound component, the Hán Việt, the tones), shown with the answer, on the pop-up
  cards and on the word's page, and editable by hand.

## [0.71.0] - 2026-11-01

### Added
- **Helm Keyboard (PC): type Vietnamese with Telex, and go round English, Vietnamese and Chinese with one shortcut.**
  Helm installs its own input method as the English keyboard (in place of US): Telex with the tone anywhere in the
  word, the new tone placement (hoà, thuý) and a spell check that leaves words such as "windows" as typed. Words go
  straight into the text, with no underline (address bars keep theirs), and never through fake Backspaces, so
  Chrome's and Edge's address bars no longer turn "đại học" into "dđại học". Left Ctrl+Shift, pressed and let go,
  goes round English → Vietnamese → Chinese (Sogou or any Chinese keyboard), with EN / VI / 中 on screen and a sound;
  V or E next to ENG in the taskbar shows the switch, and a click flips it. Every app gets back the keyboard you last
  used in it (English the first time), and the list syncs to your other PCs. Installing turns off Windows' own
  Ctrl+Shift (switch keyboards within a language); removing Helm Keyboard gives English its US keyboard back.

## [0.70.1] - 2026-11-01

### Fixed
- **Workspace: a message for one Claude tab was typed into another.** With two Claude tabs in view (side by side, or
  one in the side bar), Claude's own focus command puts the cursor in the input of every one of them, so the keyboard
  could end up in the other tab. For a session in an editor tab Helm now shows that tab again and focuses it, and types
  nothing unless that very tab has the keyboard ("Another Claude tab in VS Code has the keyboard"). The same goes for
  switching a session's model, effort or mode. Needs Helm Bridge 1.3: Helm installs it, then reload each VS Code
  window once.
- **Workspace on the phone: smooth to scroll after "Show earlier steps".** Every row of the conversation carried the
  spinning ✻ and the pulsing dot of a running step, hidden but still animating, so each "Show earlier" made scrolling
  heavier. They now animate only on the steps that are running.
- **Workspace on the phone: scrolling up while Claude works no longer snaps back to the end.** Every update from the
  PC was taken for opening another conversation, which starts at its end. The end is now followed only while you are
  at it, and never while your finger is on the chat.

## [0.70.0] - 2026-11-01

### Added
- **Habits (PC and Android): habits to quit.** Tick "A habit to quit" when you add one. A day is clean only once it
  is over, so its card asks about yesterday: tap it to mark yesterday clean, or "I slipped" to write what led to it
  (the reason is required, so the report and AI agents can show the triggers later). The card shows the run of clean
  days; slips are soft red on the grid and listed in the report with their reasons. Days left unmarked for two days
  in a row ask, like skipped days, whether you slipped or just forgot to mark them. A habit to quit is never named
  in reminders, which can show on a locked screen.
- **Habits: done in part.** Marking a day asks how much of it you did (a slider, or 25 / 50 / 75 / 100 %). The
  day's green is paler the less was done; it counts in full for the streak (showing up is what builds a habit) and by
  its share in the rates and the month bars. Opening a day marked already shows its share, to change it or unmark the
  day.
- **Habits for AI agents:** `habits_list` and `habit_report` give each habit's kind (`build` or `quit`); for a habit
  to quit `habit_check` marks yesterday clean by default and never today. `habit_check` takes a `percent`, and the
  report lists the days done in part.

### Changed
- **Habits: everything in a pop-up.** Marking a day, the celebration and the reason for skipped days or a slip open
  over the page instead of on it, so the page no longer jumps to the top. On the PC the menu stays usable; on the
  phone Back closes it (except while skipped days wait for their reason).
- **Habits on the phone: the whole year on each card**, in two half-year rows that fit the screen, instead of a grid
  to scroll sideways. The report keeps the large grid.
- Habits: a 90-day milestone celebration. Install the new version on every device before you add a habit to quit or
  mark a day in part: an older version that renames or moves a habit to quit turns it into a habit to build, and shows
  a day done in part as done in full.

## [0.69.0] - 2026-10-31

### Added
- **Vocabulary on the phone: a word pops up over your apps now and then**, as on the PC: tap the word for its
  meaning, then Forgot or Remembered; unanswered, the card goes away after a minute and a half. It uses the same "How often" choices as the PC, and "Show a word now" tries it. Vocabulary's settings show
  a button to allow "Display over other apps", which the card needs.
- **Vocabulary: a floating bubble** (off by default), see-through while you leave it alone so it hides little of the
  app below. Tap it for a word; drag it to move it (it settles against the
  nearer side); drag it onto the ✕ at the bottom to put it away until you next unlock the phone.
- **Vocabulary: keep the card and the bubble out of the apps you choose** (Settings → "Don't show in these apps",
  picked from your apps, with usage access so Helm can tell which app is open). Neither ever shows while the phone is
  sideways, so games and videos are left alone. No notification is used, and the alarm behind the card never wakes
  the phone.
- **Vocabulary: the pop-up card asks for the pinyin** of a Chinese word first, on the PC and the phone, checked like
  on the Learn tab (no tones, tone numbers or tone marks; wrong tones are close) and following the same "Chinese:
  type the pinyin" setting. On the PC the card takes the keyboard only while you type in it, and gives it back to the
  app you were in once checked; "Show meaning" skips the typing.
- **Vocabulary: Full details on the pop-up card.** One row of icons under the answer (Listen, YouGlish, Full details,
  Open in Helm, Forgot, Remembered); Full details grows the card to the screen's height with everything known about
  the word (examples, collocations, the mnemonic, words easy to mix up, the word family, synonyms, antonyms and the
  whole tree of parts), so there is no need to open Helm. Long cards scroll inside, never sideways. A typed answer
  suggests Forgot or Remembered; you still choose.

### Removed
- **Vocabulary: the home-screen widget and the word on the lock screen** are gone; the pop-up card and the bubble take
  their place. The lock-screen notification disappears by itself after the update; remove the widget from your home
  screen by hand ("Can't load widget").

## [0.67.0] - 2026-10-30

### Added
- **Habits (PC and Android): build habits day by day.** Add the habits you want to build in the settings; each gets a
  card with its title and its year as a GitHub-style grid, one square a day, greener as a streak grows. Tap the card
  to tick today (after a "sure?"), with a celebration and confetti; done habits move below the others. Tap a day of
  the grid to tick or untick it after the fact. The days before a habit started are greyed out and never counted; the
  grid starts over each January, and past years stay in the report. Each card turns from red to green with how often
  it was done in the last 30 days.
- **Habits: a reminder, and a reason for skipped days.** A habit skipped for two days or more in a row brings a daily
  reminder (tray on the PC, a notification on the phone, at the hour you choose). Back in Habits, you write why
  before anything else ("I did it, I just forgot to tick it" ticks those days instead).
- **Habits: a report** on its own tab: the year's grid of each habit (earlier years too), the current and longest
  streak, the share of days done this year and in the last 30 days, month by month, and every run of missed days with
  its reason.
- **Habits for AI agents.** `habits_list`, `habit_report` (with the reasons for skipped days, to look for patterns) and
  `habit_check` in Helm's MCP tools.

### Changed
- The confetti of Missions moved to the shared controls of both apps, so Habits plays the same one.

## [0.66.0] - 2026-10-30

### Added
- **Vocabulary: practise the pinyin of Chinese words.** On the Learn tab every card of a Chinese word asks for its
  pinyin before the answer, whatever the kind of card: no tones is fine (bujiu), or with tone marks or numbers
  (bǔjiù, bu3jiu4); wrong tones are marked close. You can still show the answer without typing; the verdict
  (Forgot or Remembered) stays yours. Turn it off in the settings ("Chinese: type the pinyin").

### Changed
- **Vocabulary: English and Chinese cards take turns at random.** The next word due, or the next new one, comes from
  either language at random, so a batch of words added in one language no longer keeps the other out of sight.

## [0.65.0] - 2026-10-30

### Changed
- **Vocabulary: the Words and Roots lists show one page at a time** (20 by default; 10, 50 or 100 in the settings,
  "Words per page"), with **Previous** and **Next** under the list and where you are ("21–40 of 135"). Before, the
  PC drew every word at once and "Show more" on the phone kept adding rows, which got slow with many words. Back
  from a word you walked to with Next, the list is on that word's page.
- **Vocabulary: a root's row shows its first 8 words** and how many more ("+12"); open the root for all of them. The
  part is now marked only in the rows on screen, so answering a card no longer redoes it for every word.

## [0.64.0] - 2026-10-30

### Changed
- **Vocabulary widget (Android): a long answer no longer pushes the buttons off the widget.** The meaning, the reading,
  each part and an example are in a list you swipe up and down; Forgot and Remembered are small ✗ and ✓ buttons on
  the top row, so they always show. A tap on the answer opens the word in Helm.

### Added
- **Vocabulary widget (Android): background, opacity and text colour,** as on the Tracker and Wallet widgets
  (Vocabulary settings → Home-screen widget).

## [0.63.0] - 2026-10-30

### Added
- **Vocabulary: make a part of the tree a word of its own.** Right-click a character or a word inside a longer one
  (hold it on the phone), or use the button on its card: 挽 of 挽昼 joins your words with "Trong 挽昼" as its note and
  waits for its analysis; one you have already opens.
- **Vocabulary: see where a part sits in each word.** In a family (Roots tab) and under "Also in your words", the part
  is highlighted inside the word: re**lat**ive, trans**lat**e; a component that is not written apart marks its
  character (救 for 攵 in 补救).
- **Vocabulary (PC): drag the pop-up card wherever you like.** It comes back to that spot next time; a double-click
  puts it back in the corner.

### Changed
- **Vocabulary: an opened word takes the whole page** (on the PC too), so a wide tree fits. **All words** (or Esc)
  goes back to the list; **Previous** and **Next** (← and → on the PC) open the words before and after it in the
  list's order, with where it stands ("3 / 25").
- **Vocabulary: a family opened on the Roots tab takes the whole tab too,** with all your words that have the part
  (and their meanings), **All roots** (or Esc) and **Previous** / **Next** (← and →).

### Fixed
- **Vocabulary (PC): the mouse wheel no longer stops over a word's tree;** it goes on scrolling the page (Shift+wheel
  scrolls a wide tree sideways).

## [0.62.1] - 2026-10-30

### Fixed
- **Windows: "GitHub refused the request (probably its hourly rate limit)".** The stable channel now reads the
  newest release straight from its download links instead of GitHub's API, which allows only 60 anonymous calls an
  hour per network address and runs out when many computers share one (an office network). The preview channel
  still uses the API.

## [0.62.0] - 2026-10-30

### Added
- **Vocabulary: type the word.** A new kind of card shows the meaning and you type the word; Helm checks it letter
  by letter (right ones green, wrong ones struck through, missing ones underlined) and says when you are one letter
  off. Chinese takes the characters (simplified or traditional) or the pinyin, with tone marks, tone numbers
  (bu3jiu4) or no tones at all. The verdict stays yours: Forgot or Remembered. On the PC the cursor waits in the box
  and Enter checks.
- **Vocabulary: words you keep forgetting get a new way to remember them.** A word forgotten four times is marked
  "Often forgotten" (also a filter on the Words tab), and Claude Code writes it a new mnemonic, a clearer explanation
  or the word that trips you up; the card then says "New way to remember it".
- **Vocabulary: word family, similar and opposite words.** relate → relation, relationship, relative, relatively,
  each with its part of speech and meaning, plus synonyms and antonyms. Words analyzed before get them filled in by
  Claude Code once; you can edit them by hand.
- **Vocabulary: "I know it" and Hide.** A word you already know goes a month away in one tap (K on the PC); a word
  not worth learning can be hidden from the cards, the pop-up, the widget and the lock screen (Words → Hidden shows
  it again).

## [0.61.0] - 2026-10-30

### Added
- **Vocabulary: words come back when you are about to forget them.** Each word climbs eight levels as you remember
  it (10 minutes, then 1, 2, 4… up to 128 days) and drops back when you forget. Learn shows the words due first, then
  new ones, and says how many are due today; once you are caught up it keeps going with extra rounds that do not
  change a word's level.
- **Vocabulary: four kinds of card.** Word → meaning, meaning → word, listen and guess, and fill the gap in an example
  sentence, or a mix of them. On the PC, Space or Enter shows the answer, 1 is Forgot, 2 is Remembered, L listens and
  S skips. Pinyin is coloured by tone, and the word can be read aloud as its answer shows.
- **Vocabulary: more to hold on to.** The agent now also gives example sentences (with their translation), words it
  often goes with, a way to remember it, words easy to mix up with it (and what tells them apart), its level (A1–C2,
  HSK 1–9), part of speech and topic. Add your own tags. Words lists them sorted A–Z, newest, weakest or due first,
  in groups, and filters by level, topic or tag.
- **Vocabulary: Roots tab.** The parts your words share, with every word of each family; practise what a root means,
  or ask Claude Code for more words with it.
- **Vocabulary: no more copying a request to Claude.** On the PC, **Analyze now** on the Add tab runs Claude Code
  without a window with only Vocabulary's tools allowed, and (unless you turn it off) Helm does so by itself a little
  after you add words, from either device.
- **Novel Reader: add a word while you read.** Long-press a word, then tap **Add word**: it goes to Vocabulary with
  its sentence as the note.

## [0.60.0] - 2026-10-30

### Added
- **Vocabulary: add words in a second, from anywhere.** In Quick Capture (Win+Alt+N on the PC, the Quick Settings
  tile or Share → "Save to Helm" on the phone) type `/v relative`, or several at once with a note:
  `/v relative, translate, 补救 | Aptis p.4`. A single word shared from another app goes to Vocabulary by itself. On
  the phone, select a word in any app and tap **Add word** in the menu over the selection: it joins the words waiting
  for the agent, with a short message, and you stay where you were reading.

## [0.59.0] - 2026-10-29

### Added
- **Vocabulary (PC and Android): learn English and Chinese words by their parts.** Add the words you meet, one at a
  time; an AI agent (ask Claude Code, through Helm's tools) breaks each one into meaningful pieces, as many levels as
  carry meaning: relative → relate + -ive → re- + lat ("mang", the same root as fer in transfer); 补救 → 补 + 救, and
  救 → 求 (gives the sound) + 攵 (gives the meaning), each with its pinyin, Hán Việt and where it comes from. Tap any
  piece for its meaning and the other words of yours that share it. Three tabs: **Learn** shows one word at a time;
  tap it to see the meaning and how it is built, then say whether you remembered (words you forget come back more
  often). **Add** takes new words and shows the ones waiting for the agent. **Words** lists the finished ones, English
  and 中文 apart, in alphabetical order (Chinese by pinyin). Listen to a word (a neural voice, British English or
  Mandarin) or hear real people say it on YouGlish; edit any meaning by hand. The phone also has a home-screen widget
  and a word on the lock screen each time the screen turns on (answer it without unlocking); the PC shows a word in a
  corner now and then, without taking the focus, as often as you choose (down to a range in seconds).
- **Helm's tools for AI agents: Vocabulary.** `vocab_pending`, `vocab_find_parts`, `vocab_save_analysis` and
  `vocab_save_analyses` (many words at once; Helm checks each before saving and says what to fix), `vocab_edit`,
  `vocab_words`, `vocab_get` and `vocab_add_words`.

### Fixed
- **Workspace (PC): the settings page shows what your VS Code windows have open now.** A conversation whose Claude
  tab you closed stayed on the list (as Ended, Done or Ready) until Helm restarted. Now the page lists, like the
  phone, the conversations open in a Claude tab and any that work or wait for you; closed ones are in History.

## [0.58.0] - 2026-10-28

### Changed
- **Workspace (phone): scroll back through the last 200 steps of a conversation, not 60.** The PC now sends a
  session's timeline in pages of 20 steps, each step with its own id from Claude's transcript. While Claude works only
  the last page is written again, instead of the whole timeline every second, and the phone keeps the earlier pages.
  Phones before this version still see the newest steps; PCs before it work as before.

### Fixed
- **Workspace: a message no longer stays "on its way" for ever when Helm on the PC stops.** If Helm closed, crashed
  or the tool was turned off while it typed a prompt (or with prompts waiting their turn), the phone kept saying "It
  keeps going". Now Helm reports them as stopped when it closes, and again when it starts; while it works on a
  command it renews it every 15 seconds, and a phone that hears nothing for a minute says so, so you can look at the
  session and send it again. If the PC answers after all, the card follows.

## [0.57.0] - 2026-10-27

### Changed
- **SSH: "Allow for this session" covers the whole server.** It allowed only that exact command, and a server whose
  user is root never offered it. Now one click lets the AI agent's next shell commands on that server run without
  asking until it disconnects, also as root (menu items likewise). Destructive commands and menu items marked
  dangerous are still asked each time. Revoke it on the AI & MCP page.

### Fixed
- **Sync: deletions waiting for you no longer stop everything else.** When another device deletes many records of a
  guarded tool at once (Wallet, Notes, Scratch, Novel Reader, Vault), only those deletions wait now; everything else
  keeps syncing both ways. Before, the whole sync stopped for up to a day, and with it the Workspace Controller: the
  phone's prompts and new sessions never reached the PC. **General → Sync** now shows the waiting deletions of any
  tool, with **Delete them here too** and **Keep and restore them**, and the sync button opens it.
- **Workspace: the phone shows exactly the Claude sessions each VS Code window has.** Helm reads the claude
  process each Claude tab runs, and Claude Code's own record of it, instead of guessing from the tab's name (cut to 25
  characters, shared by conversations with the same title): a session open in a window is listed under it even when its
  shell went to another folder, or the window has no folder, and prompts go to the window that runs it.
- **Workspace: a session no longer stays "working" (or idle) when a hook was lost.** Claude Code's own busy or idle
  corrects the state when it is newer than what the hooks said.
- **Workspace (phone): reopening a conversation shows its end.** The chat follows the end while its rows are measured
  and pictures come in, so the latest answer is no longer hidden below.

## [0.56.0] - 2026-10-27

### Added
- **SSH: run AI agents' commands without asking.** A new switch per server (SSH settings, under the AI agent
  switches): menu items and shell commands that Claude Code sends then run at once, also as root. Helm confirms it
  once when you turn it on. Still asked: menu items the server marks dangerous, and commands that wipe a disk or a
  whole folder such as `/` or `~`, restart the server, change users, SSH keys or the firewall, delete Docker volumes
  or a database, or pipe a script into a shell. Each run stays in the activity log, the AI agent tab (where you can
  stop it) and a tray notification.

### Changed
- **Novel Reader: VieNeu reads in Helm itself, on the PC and the phone; HoaiMy is gone.** Eleven women's voices of
  VieNeu-TTS v3 Turbo (Ngọc Huyền first) now run inside Helm, on the processor: no other app, no Python, no server,
  offline, and the text never leaves the device. Download the voice once in Novel Reader's settings (**VieNeu voices**,
  about 270 MB; a download that stops goes on from where it stopped). Sentences are made ahead while you listen, so
  reading no longer stops between chunks as HoaiMy did. HoaiMy (online and through a hidden Edge), the hidden Edge
  itself and the VieNeu-TTS folder setting are removed; a saved HoaiMy or VieNeu-folder voice becomes Ngọc Huyền. The
  phone's own voices and the Windows voices stay. A Chinese word pressed in study mode is still said by Xiaoxiao
  (Edge's read-aloud service, or the device's Chinese voice).

### Fixed
- **Workspace: sending to a workspace that has two VS Code windows.** An editor moved into a new window carries the
  workspace name too, and the phone said the window "was not found (or two windows have that name)". Helm now types
  into the window showing the Claude tab, and still types nothing when it cannot tell them apart. Needs Helm Bridge
  1.2: Helm installs it, then reload each VS Code window once.
- **Wallet, Tracker, Notes and Scratch on the phone: smooth to scroll again.** Their pages drew every row at once. They
  now list 5 at first, and **Show more** adds as many again: Wallet's transactions (each day still shows what was spent
  on the whole day), Tracker's To do, Completed and History, the notes and the Scratch cards. A task opened from a note
  is listed even when it is further down. Choose 5, 10, 20 or 50 in each tool's settings. The PC still lists
  everything.

## [0.55.0] - 2026-10-26

### Added
- **Novel Reader: report a sentence translated wrong.** Click (or tap) a word, then **Report sentence**: Helm shows the
  sentence, what it made of it and a box for the right translation, with a note on what is wrong. ◀ ▶ add the
  sentence before or after. On the PC a paragraph's menu has it too. Reports sync between your devices.
- **Novel Reader: the reports as a document.** **Reports** (next to Names; the flag on the phone) lists this novel's
  reports, or all of them, and marks the ones Helm now gets right. **Copy as document** puts them on the clipboard as
  Markdown, and on the PC **Save…** writes a .md file: each report with the Chinese, Helm's text, the right one, the
  note and the dictionary pieces Helm cut the sentence into. An AI on the PC reads them through the
  `novel_translation_reports` MCP tool, to improve the translation from them.
- **Novel Reader: Claude Code suggests the right translation (PC).** **Ask Claude Code** in the report form, or
  **for the rest** in the Reports list, runs Claude Code on this PC without a window (your Claude plan, no API key),
  allowed only Novel Reader's report and name tools. It reads the sentence, the paragraph and the novel's names, and
  writes back a translation, a short note on what Helm got wrong and the kind of error (word order, location, meaning,
  segmentation, pronoun, name). The suggestion shows beside your own translation and never replaces it: **Use it**
  takes it. Suggestions sync, so the phone shows them too. Needs Claude Code with Helm added (AI & MCP page).

## [0.54.0] - 2026-10-25

### Added
- **Novel Reader: find a novel by name.** Type its name instead of an address under "Scrape from web": Helm looks
  on ixdzs8, Qidian, piaotia, xbanxia and biquge.tw at once (a site that asks for a Cloudflare check is left out) and
  lists what it found; pick one to scrape it. A book's information page leads to its chapter list by itself.
- **Novel Reader: Fanqie.** Fanqie's web reader scrambles its most common characters with a font of its own; Helm
  turns them back. Without an account that has SVIP, Fanqie shows only the first ten chapters in full on the web: the
  others come back as locked chapters. If Fanqie changes its font, Helm says so instead of saving wrong text.
- **Novel Reader: read while the rest downloads.** Once the first 20 chapters of a new novel are in, "Read now" adds
  it and opens it; the other chapters go into it when they are downloaded.
- **Novel Reader: faster scraping.** Chapters download in several tabs at once (three by default, 1 to 5 in the
  settings): 78 chapters took 24 seconds instead of 80. A site that refuses so many goes on one at a time.
- **Novel Reader: covers and logins.** The cover the site shows becomes the novel's when it has none. "Log in…"
  (next to Auto, and in a novel's web menu) opens the site in Helm's own Edge to log in; later scrapes, hidden ones
  too, keep the login, for paid chapters.
- **Novel Reader: new chapters by themselves.** A novel's web menu can also "Save new chapters by itself": Helm then
  downloads and saves them when it finds them, with no preview. A Windows notification tells what was found or saved.
- **Novel Reader on the phone: "Get new chapters (on the PC)".** The phone cannot run the browser scraping needs: the
  button asks the PC through sync, and the PC (with Helm open) downloads and saves the new chapters, which sync back.
- **Novel Reader: Traditional Chinese read as Simplified.** A novel in Traditional characters (added from a file or
  scraped, xbanxia for one) is stored in Simplified, which the dictionaries are written in: on xbanxia 74% of the
  characters are then read as phrases instead of 57%. Turn it off under "Store Traditional Chinese as Simplified".

### Changed
- **Novel Reader: a web novel is stored in parts of 100 chapters**, so new chapters upload and download only the
  part that changed, not the whole novel. Older versions of Helm show such a novel empty: update the PC and the phone.

## [0.53.0] - 2026-10-25

### Added
- **Novel Reader: scrape a novel from the web, look at it first, and continue its download (PC).** Paste the address
  of a novel's chapter list under "Scrape from web": Helm reads it in Edge (a new tab of a browser you opened with a
  DevTools port, or its own hidden Edge), waits for each page to finish loading, picks the chapters out of the list
  in reading order (not the "latest chapters" block, not other books), and cleans each chapter of the site's buttons,
  notices and slogans. A chapter split over several pages is joined; a failed chapter is tried three times. When a
  site asks for a Cloudflare check, an Edge window opens for you to confirm it, and the site is remembered.
  What came is shown before anything is saved: the chapter list (failed and locked chapters marked) and each chapter
  in your reading language, with "Retry failed" for the ones that did not come. A novel added from a .txt file is
  shown the same way. A web novel keeps its address: **Continue** on its card fetches only the chapters it lacks
  (new ones, and ones that failed before), shows them, and puts them in their place; the chapter you were reading
  stays the one you are on. Turn on "Check for new chapters by itself" in the card's web menu and Helm looks a few
  times a day, quietly, and the card says how many chapters are new. Chapters already downloaded are kept until the
  novel is saved, so a cancelled run picks up where it stopped. Tested on biquge.tw, piaotia, ixdzs8, xbanxia and
  Qidian's free chapters; Fanqie scrambles its text on the web and is not supported (Novel Lens reads it on the phone).

### Fixed
- **Novel Reader: HoaiMy reads again.** Edge's online voice service now refuses the old request token (403); Helm
  sends the new one, so the HoaiMy voice works again on the PC and the phone.

## [0.52.0] - 2026-10-23

### Added
- **Quick Capture sends to Scratch.** The capture box (and its Android version) has a Scratch button: a link, an
  address or a code typed there goes into Scratch as text and reaches your other devices on the next sync. Type `/c`
  at the start to pick it, e.g. `/c https://…`. Scratch can also be chosen as where Quick Capture saves first.

### Fixed
- **Window Zones: a zone's shortcut no longer freezes the mouse and closes Helm.** Pressing Ctrl+Alt+number for an
  empty zone (or showing zone numbers while dragging) drew text in a way Windows' font call could not take; the error
  ended Helm, and while it was closing the mouse and keyboard hooks it still held made the whole PC stutter. The text
  is now drawn the right way, and a drawing error in any of Helm's overlays is logged instead of closing the app.

## [0.51.0] - 2026-10-21

### Added
- **Window Zones (PC): zones on your screens that keep their windows.** Draw zones on one monitor or several (the
  editor opens from the tool's page or with Win+Shift+`), then hold Shift while you drag a window by its title bar:
  the zones of that monitor show, and the window fits the one you drop it in. A zone holds every window you drop in
  it, like a drawer: Ctrl+Alt+its number brings its windows back when it is closed, brings it to the front when
  another app is in front, and minimizes them all when it is in front. Win+PgDn and Win+PgUp switch between the
  windows of the zone in front (the keys go to the app as usual anywhere else), with the zone's windows shown as tabs
  for a moment. Drag a window out of its zone and it gets its own size back. The tool's page lists each zone with its
  windows: open or close it, show where it is, name it, choose its number, take a window out. Zones remember their
  windows when Helm restarts, and a zone moved or resized in the editor takes its windows with it. The keys, the key
  held while dragging and the look of the zones can be changed in the settings.

### Fixed
- **Workspace Controller on the phone: the top bar's buttons line up.** The menu, History and New session icons sat a
  pixel above the middle and were each a different size, and "Aa" was text that sat lower and looked larger. They are
  now one set of icons drawn round the middle of their buttons with the same size and stroke; text size has its own
  icon (a large and a small T), and every button in the bar is the same height.

## [0.50.0] - 2026-10-20

### Changed
- **Android updates download half as much.** A release now has one APK per kind of device: phones get
  `Helm-android.apk` with only what a phone runs (about half the size it was; it also carried the code emulators
  need), emulators such as LDPlayer get `Helm-android-x64.apk`. Helm picks the right one.
- **An Android update that stops halfway goes on from there** the next time, instead of starting again from 0%, and
  Helm's log notes how long each download took.

### Fixed
- **Workspace Controller on the phone: the sync sign beside "Live" turns on the spot.** It was a text character that
  Android draws from a fallback font, so it circled around a point beside itself, and the chip grew and shrank each
  time a sync started and ended, moving the whole button. It is now a ring drawn round the status dot; the chip keeps
  its size. "Check now" in the status sheet gets the same ring.
- **Tabs on the PC: the Home, General and AI & MCP tabs no longer fade into the strip.** Their icons now take the
  theme's text colour, as clear as the tools' coloured icons beside them (also in the "+" menu).

## [0.49.0] - 2026-10-20

### Added
- **Tabs, like a browser, on the PC and the phone.** A page no longer replaces the one you were on: the menu, Quick
  access and search open each page in a tab of its own (or go to its tab when it is already open), and every tab keeps
  its page as you left it. On the PC the tabs sit above the page: drag one along the strip to reorder it, drag it off
  the strip to give it a window of its own, and drop that window on another window's strip to put the tab back
  (the tab's menu also has "Move to new window" and "Move to main window"). Ctrl+Tab and Ctrl+Shift+Tab switch,
  Ctrl+W and a middle click close, "+" opens any tool; the main window's tabs come back after a restart. The phone has
  no strip (no room for one): the app bar shows the number of open tabs, and tapping it (or "Open tabs" in the menu)
  lists them to switch, close, or open a tool in a window of its own, which Android shows beside Helm in split screen.

### Fixed
- **Workspace Controller: a message on its way shows its steps in its own session's timeline.** The big "Sending your
  message" card used to cover the chat, follow you to every tab and hold up Send everywhere until the PC answered. Now
  each step sits on the timeline's rail under your message, small and quiet like VS Code's notes ("Sent from this
  phone · 0.6 s", "✻ Typing it into VS Code… 3 s"), and once Claude has it one line says how long it took ("Claude
  received it · in 4.2 s"). Other tabs stay free: you can switch and send to another session meanwhile. A message that
  fails while you are in another tab waits for you in its tab; a new session started from the phone no longer pulls you
  over to it if you moved on.
- **Workspace Controller: Helm keeps hearing from Claude when something else rewrites Claude Code's settings.** If
  another program, or a second copy of Helm, put other hooks in `~/.claude/settings.json`, Helm stopped hearing from
  Claude without a word: the phone said "Claude did not confirm it yet" for messages Claude had, and sessions stayed
  on Working after Claude finished. Helm now watches that file while the tool runs and puts its hooks back within a
  second. A copy of Helm started on a test data folder (`--data-dir`) no longer touches Claude Code's settings at all.

## [0.48.0] - 2026-10-19

### Added
- **Workspace Controller: send pictures to Claude from the phone.** The 📎 chip in the composer takes a photo with
  the camera or picks up to 5 from the gallery; they show above the text, ✕ takes one out, and a picture alone can be
  sent. The phone turns each one upright, brings it down to 1568 px and sends it encrypted through Helm Sync (the PC
  gets the message only once its pictures are on the server). A session Helm runs outside VS Code gets the pictures
  inside the message itself. A VS Code tab gets a line naming the picture's file on the PC, and Claude may open that
  file without asking (only files Helm saved for a prompt; anything else is asked as usual). No camera or storage
  permission is asked. A PC on an older Helm does not offer it.
- **Workspace Controller: pictures show in the timeline.** Your prompts show their pictures (yours and ones pasted
  into Claude on the PC, which the PC uploads once); tap one to see it full screen. The phone shows its own photos at
  once, before the PC has its copy.

### Fixed
- **Workspace Controller: large pictures in a conversation no longer hide the steps before them on the phone.** The
  PC read only the last 512 KB of a transcript, which two pasted screenshots can fill; it now reads further back when
  that leaves too few steps.

## [0.47.0] - 2026-10-19

### Fixed
- **Novel Reader on the PC: a word held down in study mode is said even where Microsoft refuses Helm's direct
  request.** The PC now says it with Xiaoxiao through the hidden Edge that reads HoaiMy, with nothing to install. While
  HoaiMy reads aloud, reading stops for the word and starts that sentence again afterwards.
- **Novel Reader on the PC: reading aloud with HoaiMy no longer stalls after the first sentence when Edge has an update
  waiting.** Helm took the hidden Edge for gone and started another, which the first one blocked. It now also closes
  a hidden Edge an earlier Helm left running (killed, or ended by an update), which kept HoaiMy from starting at all.
- **Workspace Controller: the phone shows every Claude tab of a VS Code window.** A session whose shell went into a
  worktree, a subfolder or a Git Bash path (`/c/…`) counted as "outside VS Code", so the phone showed one tab where VS
  Code had three. A session now belongs to the folder Claude filed it under, wherever its shell goes. Tabs still open
  after VS Code reloaded come back too.
- **Workspace Controller: opening a session from History works.** A session whose tab you had closed stayed "ended", so
  reopening it from the phone opened it in VS Code but never on the phone. It shows up now, and the phone says so if
  it does not within 20 seconds.
- **Workspace Controller: commands reach the PC within a second or two.** Every hop waited 2 seconds for more changes,
  and while Claude worked the PC's updates kept pushing that wait back, so a new session could take long enough to
  look frozen. Commands and their progress now go out at once, and a stream of updates no longer holds sync back.

### Added
- **Workspace Controller: a progress card for each message, new session or reopened session.** It shows each step as
  it happens (sent, picked up by the PC, opening the tab, setting the model, typing, Claude has it) with a clock, and
  says what may hold it up when it is slow.
- **Workspace Controller: is what you see up to date?** A chip beside the PC's name says Live, how long ago the PC was
  heard from, or Offline. Tap it for the sync connection, when the PC last wrote, what it is doing in the background
  for the phone, and **Check now**. "Working…" counts the time and says when Claude's last step was.
- **Workspace Controller: go on with sessions outside VS Code from the phone.** Claude sessions in a terminal or another
  editor have their own tab. Send one a message and Helm runs it on the PC in the background (`claude -p --resume`,
  same conversation): its steps, permissions and questions come to the phone like a VS Code tab, model, effort and mode
  apply from its next run, and **Stop** ends it. The phone asks once first, because a terminal that still has the
  session open does not see these turns.

## [0.46.0] - 2026-10-19

### Changed
- **Notes is a wall of cards, like Scratch.** Each note shows its title and its text with the lines kept, so you can
  read your notes without opening them; pinned notes come first. Click a card (tap on the phone) to open it: on the PC
  the note opens over the cards, and Esc, ✕ or a click beside it closes it (it saves as you type). Right-click a card
  to pin, copy, move to the trash or restore it without opening it.
- **Scratch tidies itself: a card nobody used for 7 days goes to the trash.** Opening, copying, sending, saving or
  moving a card counts as using it, on any of your devices. A card says “trash in 1 day” in its last days, and the
  trash keeps everything until you empty it, so nothing is lost. A device that has been away waits until it has synced,
  so it never trashes what your phone used yesterday.

### Added
- **Scratch: Send to Notes.** Keeps a text for good: it becomes a new note with all its text (a .txt or other text
  file too) and the card goes to the trash. Right-click a card or press Ctrl+Shift+N on the PC (several selected texts
  become one note each); on the phone, tap the card, then **Send to Notes**.
- **Novel Reader: hear how a word sounds in Mandarin.** In study mode, hold a word down (the mouse on the PC, a finger
  on the phone, and on Novel Lens too): Helm says its Chinese in standard Mandarin with Microsoft's neural voice
  Xiaoxiao (online), a little slower than speech so each tone is clear, and the word flashes. Letting go opens nothing;
  a tap still opens the word and a double tap still reads aloud from there. Reading aloud pauses while the word is said
  and goes on afterwards. A word pressed again plays at once. When the online voice cannot be reached, the device's own
  Chinese voice says it, and goes on saying the words for ten minutes without waiting for the online one again: on the
  phone its Mandarin voice (Android Settings → Text-to-speech → Google → Install voice data → Chinese (Mandarin)), on
  the PC one added in Windows (Settings → Time & language → Speech → Add voices → Chinese (Simplified)).

## [0.45.0] - 2026-10-18

### Added – Novel Lens (Android)
- **Read the Fanqie app's pages (番茄小说) in study form.** Turn on *Helm Novel Lens* once in Android's Accessibility
  settings (Novel Reader settings → Novel Lens has the button). While Fanqie is open, a round 译 button floats over it
  (drag it anywhere); press it and Helm reads the page shown, with Chinese text recognition on the phone (offline), and
  covers the screen with it: each word with its Chinese, pinyin, Hán Việt and Vietnamese, the novel's names coloured.
  Scroll to read the whole page; **Next** turns Fanqie's page and reads the new one, **Back** the page before, **Read
  again** reads the page once more, A−/A+ change the text size, and ✕ or the phone's Back closes the lens.
- Names come from a novel of your choice in Novel Reader (by default the one open there), with the names for every novel.
- Nothing of the pages is saved or synced: the text lives in the lens only while its page is shown. Helm never reads
  other apps' content; it only sees which app is in front. Android 11 or later.

### Fixed
- **Novel Reader: reading aloud on the phone no longer hangs silently.** Skipping while paused plays again, pausing
  right at the end of a chapter stays paused, and a sentence the phone's player leaves stuck with the screen off is
  started again once, then skipped.

## [0.44.0] - 2026-10-13

### Fixed
- **Novel Reader: a novel that fails to download no longer closes Helm on the phone.** Opening it says the connection
  dropped or took too long, and opening it again tries again.
- **Novel Reader: syncing to a phone is faster and survives a weak connection.** Files download three parts at a time,
  a part that drops is asked for again, and a slow connection gets minutes instead of 60 seconds per part. Opening a
  novel says when it is the dictionaries that are still downloading (with how far), not the novel.
- **Novel Reader: Chinese characters no longer turn into boxes on some phones.** Android now draws Chinese with the
  phone's own simplified Chinese font everywhere in Helm (study mode, the 中文 view, the word editor).
- **Novel Reader: a cover that could not be fetched is fetched again** instead of staying blank.

### Changed
- **Novel Reader no longer keeps any sound on the disk.** Reading aloud holds the sentences ahead and the ones just
  heard in memory only; the "Download audio" menu (this chapter, the next 10, the whole novel) and the "Downloaded
  audio" settings are gone, and the sound older versions kept is deleted (it had grown past 100 MB).
- **Dictionaries sync gzipped**, about a third of the size to download (VietPhrase 28 MB → 9 MB), for dictionaries
  downloaded or imported from now on; each device also drops its second, encrypted copy of them (about 35 MB).
- **The hidden Edge that reads with HoaiMy no longer downloads Edge's own components**, and the ~450 MB they took in
  Helm's cache is deleted.

## [0.43.0] - 2026-10-13

### Changed
- **Workspace Controller on the phone now looks and works like Claude's panel in VS Code**, in VS Code's Light or
  Dark Modern colours (following Helm's theme). A tab per VS Code window and, under it, a tab per Claude session open
  in that window (a spinner while Claude works, a red dot when it waits for you, a blue dot for an answer you have not
  seen); both rows scroll sideways and their edges show how many hidden tabs need you (tap to go there). The
  conversation follows Claude live, step by step: "Thought for 4s", each tool call with what went in and the start of
  what came out (and "Running…" while it runs), answers drawn as Markdown with lists, code and tables. Switching tabs
  is instant once a tab was opened, and closing a tab takes it away at once.
- **The composer shows Claude Code's chips**: "/" for commands and skills, how much context is used, the session's
  time, the subagents at work (tap for what each one does now), the model with its effort, and the permission mode.
  Tap the model for Claude Code's own model list with five effort levels and Ultracode; tap the mode for Manual, Edit
  automatically, Plan and Auto. The phone switches them in VS Code (/model, /effort, Shift+Tab).
- **History** (clock button) lists the real sessions Claude Code kept for that project, by day, with a search; tap an
  earlier one to open it again as a tab in VS Code.
- **Text size** (Aa button) for the conversation and plans, 85% to 175%, kept on the phone. The page uses the whole
  screen: Helm's title bar gives way to the page's own bar, whose ☰ button opens the menu.

### Added
- **Approve a plan from your phone.** When Claude in plan mode presents its plan, the phone shows it in its own Plan
  tab; approve it into Auto, Edit automatically or Manual, or keep planning and tell Claude what to change.
- Helm Bridge 1.1 tells Helm which Claude tabs are open in each window and can close one. VS Code picks up the new
  bridge after *Developer: Reload Window* (or a restart); until then the phone works as before.

### Removed
- The quick replies under the composer.

### Fixed
- Helm never presses a key in a VS Code window unless Helm Bridge in that very window says it has the keyboard: a
  second window with the same title (another VS Code, a test copy) could otherwise get the keys.

## [0.42.0] - 2026-10-13

### Added
- **Workspace Controller (PC and Android): steer the Claude Code sessions in VS Code from your phone.** On the PC,
  turn it on and Helm adds its own hooks to Claude Code's settings (next to your other hooks, which stay as they are;
  a backup of the file is kept before Helm first changes it) and installs Helm Bridge, a small VS Code extension that
  lets Helm open a Claude tab and type into it. The PC page manages what is connected: each VS Code window with its
  Claude sessions, and a Connected switch per window and per session (a disconnected one never leaves the PC). On the
  phone, pick the PC, then a tab per VS Code window (with a count of what finished or waits for you), read the
  conversation (newest first), send the next task, start a new session with a model, use "/" for Claude Code's own
  commands and skills, or one of the quick replies; the phone shows when Claude received it. Everything goes through
  Helm Sync, end-to-end encrypted, so the phone and the PCs must sync with the same account; several PCs never mix.
- **Workspace Controller: approve from your phone, and notifications.** When Claude asks to use a tool or asks you a
  question, the PC can hold the request for the phone (PC setting *Approve from your phone*: when you are away from
  the PC, which is the default, always, or never). The phone shows exactly what would run (the command, the file),
  Allow asks once more, Deny can carry a reason Claude reads, and a question shows its choices or takes your own
  words. If the phone does not answer in time, or you come back to the PC, VS Code asks as usual. On the phone,
  *Run in background and notify* keeps watching your PCs while Helm is closed and notifies when a session finishes
  or waits for you, one group per VS Code window; tapping opens that conversation.
- **General → Running in background (PC and Android).** Every tool that keeps something running is listed with a
  Stop button.

## [0.41.0] - 2026-10-12

### Added
- **Shortcut Guide (PC): hold Ctrl, Alt or Win to see the shortcuts of the app in front.** After a moment (0.7 s by
  default) a see-through strip along the bottom shows the key you hold with a "+", then a grid of keys with what each
  does: that app's first (VS Code, Visual Studio, Rider, Unity, Slack, Edge and Chrome, Firefox, Windows Terminal,
  Teams, Discord, File Explorer), then the ones most apps share, then Windows', leaving out the basics everyone knows
  (copy, paste, undo, Alt+Tab …). About 40 at once on a 1080p screen. Add Shift while it shows to see the Ctrl+Shift
  ones. Press any key, click or let go and it is gone; it never takes the focus, so the shortcut still reaches the
  app, and letting go of Win or Alt afterwards does not open Start or the menu bar. Its page lists every app's
  shortcuts: edit any of them (keys, what it does), mark the ones everyone knows as Basic, delete what you never use
  (a built-in one can be restored, an edited one reset), add your own (chords like Ctrl+K Ctrl+C too) or a whole app
  by its process name, and preview the guide. Settings: which keys open it (Shift is off by default), how long to
  hold, skip the basics, bottom or centre, background opacity, rows of keys, excluded apps, not over full-screen
  games.

### Removed
- **Command Palette.** The Alt+Space search box is gone, with the search results the tools offered it. Alt+Space opens
  the Windows window menu again. Its settings file stays on disk and is ignored.

## [0.40.0] - 2026-10-11

### Added
- **Novel Reader: study mode, for learning Chinese while reading** (PC and Android). Choose *Study* in the reader's view
  menu: every word shows its Chinese, its pinyin and its Hán Việt above the Vietnamese, in blocks that wrap like text.
  Reading aloud still reads only the Vietnamese. The pinyin comes from mozillazg's lists (MIT, about 2 MB, by phrase
  first so 银行 reads yín háng), downloaded the first time you choose study mode and synced like the other
  dictionaries. Each row can be hidden (settings on PC, the reading options on the phone), and the word popup shows the
  pinyin too.
- **Novel Reader: larger or smaller text from the reader.** A− / A+ next to Names on PC, with Ctrl + mouse wheel,
  Ctrl + = / Ctrl + − and Ctrl + 0; on the phone A− / A+ in the reading options, or a two-finger pinch on the text.

### Fixed
- **Novel Reader (PC):** a new text size or another view no longer moves the reading place to another paragraph.

## [0.39.0] - 2026-10-11

### Removed
- **Watch Later** is gone from Helm on PC and Android: the tool, its page, its share target and its settings. Videos
  you saved stay in your sync data but are no longer shown; Helm no longer downloads videos with yt-dlp. Sharing a
  link from the phone now offers Notes and Tracker.

## [0.38.0] - 2026-10-11

### Added
- **Novel Reader (PC): the paragraph under the mouse is marked for reading by eye.** Its sentences show apart in two
  shades, what is said in quotation marks in violet, and in each clause the subject is bold blue, the verb orange and
  the object green. The roles come from the Chinese words, through a part-of-speech list (jieba's, MIT) built into
  Helm, with rules for Chinese word order, so they are usually but not always right. Two switches under Text in
  Novel Reader's settings turn the marks or only the grammar colours off. The sentence being read aloud keeps its own
  highlight.

### Fixed
- **Novel Reader: paging by hand while reading aloud is paused no longer starts reading.** Picking another chapter
  after a pause read on there in the background, so play then started in the middle of a chapter and pause or stop
  seemed not to work. Now it stops, and play reads the chapter you reached from its start.
- **Android: scrolling Novel Reader's chapter list, or opening its settings, no longer closes the app.**

## [0.37.1] - 2026-10-10

### Changed
- **The sync button is one glyph that only changes colour**, on PC and Android, without a button look: accent and
  turning while syncing, green for a moment after a sync, red on a problem, faded when offline or not set up. On
  Android it now turns around its centre instead of its corner.

### Fixed
- **Novel Reader (PC): closing the names panel gives the text its width back.** The text fills the page beside the
  panel and all of it without, instead of staying 900 pixels wide. Opening or closing the panel (or resizing the
  window) keeps the paragraph you are reading at the top, and no longer moves the saved reading place.
- **Novel Reader:** the AI name scan's result is no longer covered by a progress line arriving late.

## [0.37.0] - 2026-10-10

### Changed
- **Novel Reader: the AI name scan uses Claude Code on your PC instead of an API key.** Choose *AI: Claude Code on this
  PC* under Finding names; *Scan for names* then runs Claude Code without a window, allowed only Novel Reader's tools.
  It reads the possible names through Helm's MCP server and adds the real ones while you watch, with your own Claude
  plan. It needs Claude Code installed and Helm added to it on the AI & MCP page. On the sample novel it took about two
  minutes and added 79 names. *Stop* ends it and keeps what it added. The names sync to the phone, which uses the logic
  scan itself. The Anthropic API key and model settings are gone.
- **AI & MCP: Novel Reader's tools.** Any AI agent can now find a novel's names: `novel_list`, `novel_name_candidates`
  (each with its count, Hán Việt reading, the logic scan's opinion and sentences where it appears), `novel_names`,
  `novel_add_names` and `novel_ignore_names`. Ask Claude Code, for example, "find the character names of my novel … in
  Helm".
- **Novel Reader: no pause between sentences.** Voices leave silence at both ends of every sentence, which added up
  to almost half a second between two sentences. It is now cut (also from audio downloaded before), so the next
  sentence follows at once. Measured from what was heard: from 0.41–0.51 s down to 0.08–0.11 s on the PC (VieNeu),
  0.10–0.14 s on Android (Google's voice). The pause between paragraphs now starts at 0.15 s and can be 0.
- **Novel Reader: downloading ahead goes on into the next chapters without stopping**, until it is *Chapters
  downloaded ahead* (2 by default, 1 to 10 in settings) past the chapter being read. It moves on as reading does, and
  goes no further, so nothing is downloaded that may never be heard. The voices on this PC (VieNeu) now make four
  sentences at once.

### Fixed
- **SSH:** a wrong passphrase for a key always says so. About one wrong passphrase in 256 used to show a technical
  error instead.

## [0.36.0] - 2026-10-10

### Added
- **Novel Reader: names are found by themselves.** The first time a novel is opened, its character names are looked
  for and the sure ones are added to its names, so "林宛" reads "Lâm Uyển" instead of "Rừng uyển" without saving each
  name by hand. Two ways to find them (settings → Finding names):
  - **Logic** (free, offline): from how the words are used in the novel. A name stands next to punctuation, after
    words like 对/向 and before words like 道/说. Grammar words, pieces of idioms, and words stuck to a name are left
    out, and so is anything used only a few times.
  - **AI**: Claude reads each possible name in a couple of its sentences, with your own Anthropic API key. Choose
    Haiku 4.5 (a few cents a novel), Sonnet 5.5 or Opus 5.5. The cost is shown before it runs. The key stays
    encrypted on the device, and only the possible names and their sentences are sent, not the novel.

  Found names are marked "found automatically" in the names panel, with *Undo found names*, and sync like the others.
  A name you saved is never replaced. A found name you delete, or a suggestion you dismiss, is not added again.
  Doubtful ones (houses like 林府, names without a common surname) are listed under Suggestions. *Scan for names*
  looks again.

## [0.35.0] - 2026-10-10

### Added
- **Novel Reader** (PC and Android): read Chinese web novels in Vietnamese. Add a .txt file (UTF-8, UTF-16 or GB18030/GBK; chapters
  are found by their headings, "第12章", "番外…", or the way downloaders lay them out) and it is converted the
  QuickTranslator way with the VietPhrase, Names, Hán Việt, LuatNhan and Pronouns dictionaries, a chapter at a time.
  Click a word to see its Chinese, Hán Việt and known meanings, widen or narrow the selection, and save a name or a
  meaning for this novel or for all of them; the chapter converts again at once. *Find names* suggests likely
  character names with their Hán Việt reading. Read aloud like an audiobook with Microsoft's natural Vietnamese voice
  HoaiMy (online; a Vietnamese Windows voice takes over offline): a player bar to pause mid-sentence, skip by
  sentence or paragraph and seek through the chapter, a sleep timer that fades out, the media keys and headset
  buttons, speed ([ and ]), pitch, volume and the pause between paragraphs. The paragraph and sentence being read are
  highlighted and followed as it reads (scroll away and *Back to reading position* returns); double-click a sentence
  or use a paragraph's ▶ to read from there, and it goes on with the next chapter. While it reads, the rest of the
  chapter (and the start of the next) downloads ahead and is kept on the PC, so listening again plays at once and
  offline; *Download* fetches this chapter, the next ten or the whole novel for listening offline (✓ in the chapter
  list), and the settings show and clear the downloaded audio. Each novel is a private folder that syncs end-to-end encrypted with Helm Sync: its text,
  the names and meanings you saved, and where you stopped reading; opening Novel Reader continues the novel read last,
  where it stopped, and offers to jump ahead when another device read further. The dictionaries download once
  (*Download dictionaries*, sources editable) or import from files, and sync too, so a new device or a reinstall
  gets them by itself. Give a novel a cover picture (or keep the drawn one) on its card in the library; covers sync too.
  Voices on the PC: HoaiMy through a hidden Microsoft Edge (starts in about half a second), HoaiMy online, and the
  female voices of VieNeu-TTS running on the PC itself (a local server Helm starts and stops; set its folder in the
  settings).
- **Novel Reader on Android**: the same library, reading, names and sync on the phone, and reading aloud that keeps
  going with Helm in the background or the screen off, chapter after chapter (the whole next chapter downloads ahead).
  Pause, skip and stop from its notification, the lock screen, headphones or a watch; a call or another app playing
  pauses it and it goes on afterwards, and unplugging headphones pauses it. It reads with the phone's own Vietnamese
  voices (offline, e.g. Google's; *Get Vietnamese voices* installs them) or HoaiMy online. Tap a word to fix it,
  double-tap to read aloud from there; chapters, reading options and names open as sheets.

## [0.34.0] - 2026-10-07

### Added
- **Scratch** (PC and Android): a scratch space on every device for the photos, videos, files and text you move around.
  On the phone: Share → *Helm Scratch* from Gallery or any app (one or many at once), or *Files*, *Text*, *Paste*.
  On the PC there are no buttons: Ctrl+V adds the files, screenshot or text you copied, or drop files on the page.
  Everything shows as a wall of cards with its content (a text in full, a photo at its shape). On PC click a card
  (Shift+click or Ctrl+click for more, Ctrl+A for all), then Ctrl+C copies (several texts as one, files all at once),
  Delete moves to the trash, Shift+Delete deletes for good (asked first), Enter opens; right-click for Save as. On the phone each card has Copy and Delete, and a tap shows Open, Share and Save to phone. Drag a card onto
  another to move it (hold, then drag, on the phone); the order syncs. Files are encrypted on the device before they
  upload, like Vault attachments. Deleting moves to the trash (the bin filter); deleting from the trash removes it
  from every device. *Free up space* drops this device's copies of uploaded files (they download again when opened).
- **Scratch: Send to clipboard**: (PC: Ctrl+Shift+C) puts a thing on this device's clipboard and on every other device that is syncing at
  that moment (text as text, a file as a file, a photo also as a picture on PC). Only a fresh signal (under 2 minutes)
  is followed, so a device that comes online later never overwrites its clipboard; files over 100 MB are not copied
  by themselves. Each device can turn receiving off in Scratch's settings.

## [0.33.0] - 2026-10-07

### Added
- **SSH: AI agent tab** (PC). Once an AI agent runs something on a server (`ssh_exec` or `ssh_menu_run`), the SSH page
  shows an *AI agent* tab beside *Terminal*: each command, its output as it arrives and how it ended (exit code, time
  limit, error output). Switch tabs at any time: your shell keeps running and stays yours while the agent works. The
  tab is read-only, marks new activity with a dot instead of taking over, and has *Stop* (the agent is told you
  stopped it) and *Clear*.

## [0.32.0] - 2026-10-07

### Added
- **SSH: shell commands for AI agents** (PC). A second switch per server, *AI agents may run shell commands*, lets an
  AI agent run commands with the new `ssh_exec` tool on a server you connected in Helm. Every command is shown to you
  exactly and asked first; *Allow this exact command for this session* covers only that one command line. As root,
  every command is asked each time. Simple status commands (`uptime`, `df -h`, `ps`, `ls`, `pm2 ls`,
  `systemctl status`, `docker ps`, `git status`…) can run without a question (*Status commands without asking*, per
  server); they still show in the activity log. See docs/mcp-security.md.

## [0.31.0] - 2026-10-07

### Changed
- **AI & MCP** (was *Claude & MCP*): Helm's tools are for any AI agent, not only Claude. The page, its switches, the
  approval dialog, notifications, the SSH "AI agents may use this server's menu" switch and the Missions hints now say
  *AI agents*, and the approval notification names the client that asks.
- The **sync button** (Windows title bar and Android app bar) keeps one sync icon in every state: it turns while
  syncing, shows a tick for a moment when a sync finishes, fades when offline or not set up, and turns red with a dot
  on a problem. Windows and Android now look the same.

### Added
- **Other MCP clients** card on the AI & MCP page: the command that starts Helm's MCP server and the usual
  `mcpServers` entry, to connect Cursor, Windsurf, Gemini CLI or any other MCP client.

## [0.30.0] - 2026-10-07

### Added
- **Claude & MCP** page (PC, after General): turn Helm's tools for Claude on or off, allow or forbid changes, and see
  exactly which tools Claude can reach (read / change / remote). Connect Claude Code (terminal and VS Code extension)
  with one click (*Add for me* runs `claude mcp add`, *Remove* takes it out again), or copy the ready-made config for
  VS Code's agent mode and Claude Desktop; each client shows whether Helm is added, and says so when it points to
  another Helm. *Connections* shows which Claude clients are connected now, since when and how many tools they
  called, and disconnects one. [docs/mcp.md](docs/mcp.md) explains each client.
- **Permissions** on that page: *Ask before every change*, whether Helm runs as Administrator, the calls allowed for
  this session (*Revoke*), and an activity log of every call that changes something or runs on a server
  (device-local, last 500, *Clear*).
- **SSH for Claude**: `ssh_servers`, `ssh_menu`, `ssh_menu_choices` and `ssh_menu_run` let Claude use a server's
  menu, never a shell, and only on servers connected in Helm with *Claude may use this server's menu* on (off by
  default, PC). Every run is asked first with the exact command line, runs without a terminal, with a timeout and at
  most the last 64 KB of output. Menus can mark items `readOnly`, and `"agents": false` keeps an item away from Claude
  ([protocol](docs/ssh-menu.md)).
- **Missions for Claude**: update, start, pause, resume or abandon a mission, skip or reopen a step, tick a step's
  checklist and edit a step or its note.
- **Tracker for Claude**: add lists, add subtasks to an existing task, add daily repeating tasks, stop a repeat and
  mark a task started.

### Changed
- **Navigation groups** say what is inside: Planning (Notes, Tracker, Missions, Quick Capture), Money & Media (Wallet,
  Watch Later), Security & Servers (Vault, SSH) and Windows & Desktop (Always on Top, Command Palette), on PC and
  Android. "System Tools" and "Advanced" are gone.
- **Claude asks first when it matters**: changes while Helm runs as Administrator (or when you ask for it), and every
  command on a server. The dialog says who asks, what will happen, why Helm asks and the exact command; Deny is the
  default and no answer in 2 minutes means no. *Allow for this session* stops repeats of the same change; commands as
  root or marked high are asked every time.
- **SSH menu**: no longer a tab that replaces the terminal. The **Menu** button next to *Disconnect* opens a popup over
  the terminal; choosing an item types its command into the terminal, so its output shows there next to everything
  else and Ctrl+C stops it. An item with parameters (Restart app) opens a small form in the popup first; dangerous
  items still ask, showing the line Helm will type. The command starts with a space, which keeps it out of bash's
  history.

### Removed
- **Claude Chat**. Use Claude Code in VS Code (or the terminal) instead: it reaches your notes, Tracker, Missions and
  servers through Helm's MCP server (see the Claude & MCP page). Your chat settings and history stay on disk.

### Security
- Helm's MCP pipe checks each caller (this machine, this user) and its elevation, serves at most 8 connections and
  caps message size; more than 10 questions a minute are refused; secret arguments are hidden in the dialog and the
  log. Switching Helm's tools off, or switching changes off, ends the connections that are open.
- Helm reads only its own `helm` entry in the clients' config files, never other servers' settings or tokens.
- A tool that runs something on another machine is refused unless Helm can ask first. Server output is passed to
  Claude as data, never as instructions; a root user or a high-danger item is asked with a stronger warning.

## [0.29.0] - 2026-10-06

### Added
- **SSH menu** (PC): a *Menu* tab next to the terminal shows what the server offers to run, as the server itself
  describes it: one program on the server (`~/.helm/menu`, or a path set per server) lists its items as JSON and runs
  them, so the menu always matches that server ([protocol](docs/ssh-menu.md)). Items are buttons with a form (lists the
  server fills, text, numbers, switches) or views that refresh themselves; output is a live log, a table with buttons
  on each row, or a few figures. Items marked dangerous ask first, and the riskiest show the exact command. Helm
  checks every value against what the menu declared and quotes each argument, so nothing typed can run as a command.

### Fixed
- **SSH**: *Install this device's key* now shows for every server that signs in without this device's key, also with
  a password or key from Vault and with a key file (0.28.0 offered it only after typing a password). Once installed,
  the server signs in with the key and forgets the Vault field or key file it used.

## [0.28.0] - 2026-10-06

### Added
- **SSH** (PC and Android): a terminal on your servers, in Helm. Add a server as `user@host` (or `user@host:port`), choose it and
  *Connect*; the session keeps running while you use the rest of Helm, and each server keeps its own. Helm signs in
  with an Ed25519 key it makes for this device (*SSH settings → This device's key*: copy the public line into
  `~/.ssh/authorized_keys`), or with a password you type each time. Signed in with a password, *Install this
  device's key* adds the key to the server for you and the next sign-in uses it. Copy and paste as in Windows
  Terminal (Ctrl+C with a selection, Ctrl+V, right click); the text size is in the settings.
- **SSH**: *Import from SSH config* adds the servers you already use with the ssh command (`.ssh\config`), with
  their key files (Helm keeps only the path) and the server keys `known_hosts` already trusts, so they connect with
  one click. A server can also sign in with a key file you choose (its passphrase is asked when needed), or with a
  password or private key kept in **Vault**: pick the item and field, and Helm reads it when connecting (Windows
  Hello opens a locked vault when quick unlock is on; otherwise *Open Vault*).
- **SSH on Android**: the same terminal on the phone, with a key bar for what a phone keyboard lacks (Ctrl, Esc,
  Tab, arrows, Home/End, `| ~ / -`, paste, show the keyboard); Enter and Backspace from the keyboard work, and the
  terminal fits the screen above the keyboard. The phone's own key is protected by the Android Keystore; a password or
  key can also come from Vault (fingerprint unlock). Key files and *Import from SSH config* are on PC only.

### Security
- **SSH**: the device key's private half is encrypted for your Windows account (DPAPI) and never synced, exported or
  shown; passwords are never saved. A server's key is shown with its fingerprint the first time and pinned; if it
  changes later Helm refuses to connect (there is no "connect anyway"). Algorithms OpenSSH retired (SHA-1, CBC, DSA)
  are not offered. The terminal page is served from Helm itself with a strict content policy: no network, no links
  that open, no browser shortcuts; pasting text with line breaks asks first. Nothing typed or shown is written to
  disk or to Helm's logs. A server signing in with Vault keeps only which item and field; the value is read once per
  connection while the vault is unlocked, and other tools see field names, never values, two-factor secrets or files.

## [0.27.0] - 2026-10-06

### Changed
- **Wallet**: the debt book moved here from Tracker. *Money* and *Debts* sit side by side at the top of Wallet;
  *Debts* has the same book as before: who owes you and whom you owe, repayments that bring a balance back to 0,
  due dates (+1 day, +1 week, +1 month), notes linked to a person, and *Settled*. Your debts are copied over by
  themselves the first time this version runs, with nothing to do; notes linked to a person still are. Update Helm
  on every device: an older version keeps showing the Tracker's old book, and a debt added there is copied over the
  next time a new version checks.
- **Wallet**: a transaction can go in the debt book. Open it and choose *Lent, borrowed, paid back* (the person icon
  on the phone): pick the person and the kind, and its money becomes a debt entry. It then counts neither as
  spending nor as income, and the entry shows the bank icon. Deleting the entry puts the transaction back with the
  ones to categorize.
- **Tracker** is for to-do lists only. Its calendar, its .ics file and its daily reminder still show the debts that
  are due, from Wallet; tap one to open it there. *Quick Capture* `/d Nam 200k` and Claude's tools (`wallet_debts`,
  `wallet_add_debt`, which replace `tracker_debts` and `tracker_add_debt`) write to Wallet. Tracker's CSV no longer
  has the person, amount and direction columns.

## [0.26.1] - 2026-10-05

### Changed
- **Wallet**: an amount gets its thousands separators as you type it, in a new transaction and when you edit one
  (1000000 reads 1.000.000), as in Tracker's debt book. *50k*, *10tr* and *1.5tr* still work as before.

### Fixed
- **Wallet** (Android): in *Spending by category*, the bar of a large share no longer runs left over the
  category's icon; every bar starts under the name.
- **Tracker**: a '.' or ',' you type in a debt's amount is kept, so *1.5k* can be typed; before, it vanished
  as soon as you typed it.

## [0.26.0] - 2026-10-05

### Added
- **Missions**: a step's resources can carry what you need to study, not only links. A resource can have a label
  (*Vocabulary*, *Grammar*, *Mock test*… in your own words), a text (the theory, where the test is and how to open it)
  and a table whose columns the plan names for its subject (*Word / Pinyin / Meaning*, *Formula / When to use*). Tap a
  resource to open it on the current step or in the roadmap; *Copy* puts it on the clipboard, with the table as columns
  that paste into a spreadsheet or a flashcard app. The prompt asks the AI to write this content in, and Claude can
  write it through `mission_create` and `mission_replan`. Older Helm versions still show each resource as one line.

## [0.25.0] - 2026-10-05

### Added
- **Wallet** (Android): Techcombank sends no notification for a payment you make in its app. When the next balance
  a bank gives shows money that went out (or came in) without a notification, Helm asks what it was, with the likeliest
  categories and *Later* (saved to categorize). Nothing is saved unless you tap a button, and it does not ask about an
  amount you already typed in. Settings → Wallet → *Ask about missing payments* turns it off.

### Fixed
- **Wallet** widget (Android): a large balance no longer spills out of the ring. The balance is now drawn inside the
  ring, in full when it fits and shortened (12.4M ₫) when it does not, whatever size the launcher really gives the
  widget.

## [0.24.1] - 2026-10-05

### Changed
- **Android** uses less battery in the background. Wallet's notification reader keeps Helm running all day, so sync
  now checks for other devices' changes every 30 minutes in the background instead of every 5 (and not at all while
  Battery Saver is on). Your own changes are still sent within seconds, and opening Helm fetches the rest at once.
- **Vault**: the one-time codes count down only while the vault is open, instead of waking Helm every second for as
  long as it runs (on the PC too).

### Fixed
- **Wallet** widget (Android): the middle of the ring always shows your balance, never the period's spending. The
  balance is everything received minus everything spent, not the banks' own balances: cash you take out is still your
  money, and what you spend from the bank is subtracted as it is read. Transfers between your own accounts count as
  neither.

## [0.24.0] - 2026-10-05

### Changed
- **Wallet** (Android): the home-screen widget is new. Your balance (the latest balance each bank gave, added up over
  your accounts) sits in the middle of a ring; tabs pick **today, this week (from Monday), this month or all time**, and
  the widget shows what you spent and earned in that period. The ring splits the spending by category, or, if you
  prefer, compares it with the balance. A red dot counts the transactions waiting for a category and disappears when
  there are none. It fits from 2 × 2 (one button steps through the periods) to 4 × 3 (a title, full tab names and
  five categories with their shares). Settings → Wallet → Home screen sets the ring, background, opacity, text colour,
  and can hide the balance from anyone who sees your home screen.
- **Tracker** and **Wallet** widgets (Android): the *Transparent* background now takes the phone theme's colour at the
  opacity you choose (35 % when you first pick it) instead of being fully clear, so the text stays readable on any
  wallpaper. A Tracker widget already set to Transparent switches to 35 %.

### Security
- **Vault**: the count of wrong vault passwords (which makes Helm wait longer after each one) is now kept in a file
  only this Windows user (or this phone) can read, instead of the readable settings file, so it can no longer be reset
  by editing or deleting a file. A deleted or damaged count is treated as a recent wrong password: one short wait. The
  first password unlock after updating, on a new device, or after resetting settings may ask you to wait 2 seconds once
  (it says so, instead of claiming wrong passwords).
- **Vault** (Android): the fingerprint quick-unlock file is now protected by the phone's keystore too. Quick unlock
  turns itself off once after updating: unlock with the password and turn it on again in Vault settings.
- **Vault** (Android autofill): a login remembered for an app is now tied to who signed that app, so a fake app that
  took the same name (installed from a file) is never offered it. Logins remembered before this update are offered
  in one tap again after you pick them once with *Choose from Helm Vault…* in that app.
- **Vault** (PC): the key Windows Hello quick unlock keeps is now made with a random salt, like every other key in the
  vault. Quick unlock keeps working; the file is updated by itself the next time you use it.
- **Vault**: saving the Emergency Kit as a file (on the phone, or as a PDF) now says plainly that it opens the whole
  vault without the password: print it or move it to a USB stick, then delete the file.

## [0.23.2] - 2026-10-05

### Fixed
- **Wallet** (Android): when Android 13 or later blocks notification access for Helm ("Restricted setting", because
  Helm is installed from a file), the Wallet page now says how to allow it: try turning Helm on once and close the
  message, then App info → ⋮ → *Allow restricted settings*, then turn Helm on again. A button opens App info.

### Security
- **Wallet** never keeps a one-time code (OTP, verification code, password) from a bank's notification, not even in
  the list of notifications it could not read. Codes that 0.23.0 and 0.23.1 kept there are deleted.
- **Wallet** reads only the banks' own apps, by their exact package name, and SMS whose sender is exactly the bank's
  name, shown by the phone's SMS app. Another app can no longer add transactions by naming itself like a bank or an
  SMS app, and a contact called "ACB …" is no longer read.
- Releases wait for the owner's approval before anything is built with the signing key, and a release is published
  only once all its files are attached.

## [0.23.1] - 2026-10-04

### Added
- **Wallet** (PC and Android): see where your money goes. Helm on the phone reads **Techcombank** and **ACB** balance
  notifications (their apps, or their SMS) and saves each transaction by itself: the amount, the balance after it, the
  account, the description and the time. The same transaction from the app and the SMS is saved once. Transactions
  sync end-to-end encrypted to your PC.
  - **To categorize**: each new transaction waits with a few likely categories as buttons (those of similar earlier
    ones first); one tap files it, and Helm offers to file the similar ones too. A description you always put in the
    same category is filed by itself (marked *auto*). Need a category that is not there? Type its name right on the
    transaction (or when adding one by hand) and it is made and used.
  - **What was it?** After a payment the phone shows a quiet notification with three categories as buttons, so you can
    file it without opening Helm.
  - **Charts**: the month's **cash flow** (money in, spent and net as bars on one scale), the **budget** meter with a
    mark where spending would be on track today, **spending by category** as a donut with its legend, **spending by
    day** with the budget per day, and the **last 6 months** of money in and spent side by side (click a month to
    open it). Point at (or tap) a slice or a column to read its numbers.
  - **Categories with an icon and a colour**, everywhere they appear: rename, hide or recolour the built-in ones, add
    your own and pick from 45 icons and 8 colours (chosen to stay apart for colour-blind eyes). *Between my accounts*
    counts neither as spending nor as money in.
  - Add cash by hand with its day and time, or with `/s 50k coffee` (`/s +2tr bonus` for money in) in Quick Capture.
    Every transaction of the month by day, with filters and search; click one to change its category, edit it, see the
    bank's notification, or delete it.
  - An Android **home-screen widget**: this month's spending against the budget, today's, how many transactions wait
    for a category and the top categories.
  - Settings: notification access (with the steps for Android's *Restricted setting*), which banks to read, **Try a
    notification** (paste one to see what Helm reads), the notifications Helm could not read, and CSV export.

### Changed
- **One box for a day and a time**, everywhere (Wallet, Tracker's due dates, Missions' deadlines). On PC, type it the
  way you say it ("hôm qua 18h45", "mai 9h", "thứ 6", "3/10 14:30", "3h chiều") and the line under the box shows what
  Helm read; or tap a shortcut (Now, Yesterday, Tomorrow, In a week…); or open the panel with the month, the times and
  the exact minutes. On the phone the box opens one sheet: a strip of days to swipe and hour and minute columns.

### Fixed
- On a narrow window the sync button no longer slips under the minimise button; it is one plain glyph, as on Android.

## [0.22.0] - 2026-10-03

### Added
- Missions: **Re-plan**. Behind, ahead, or something changed? Say what (optional) and copy the prompt: it carries
  what you have done, how long each step took and what is left. Paste the AI's new plan and check it; the steps not
  done yet are replaced, the done ones stay. Claude can do the same (`mission_replan`).
- Missions: a **daily step reminder** (PC and Android), once a day at the hour you pick, with the step each mission in
  progress is on; missions you already moved on today are left out. Turn it off or try it in the Missions settings.
- Missions: **share an AI's answer to Helm** on the phone (Share → Save to Helm), or paste it into Quick Capture on
  the PC (`/m`): the mission in it is saved, ready to start.
- Missions: **save the summary to Notes**.
- Missions: **badges** across all your missions (first step, ten steps, a full week in a row, mission complete, ahead
  of plan, beat the clock, comeback…), at the bottom of the Missions page; a step that earns one says so.
- Missions: a **home-screen widget** on Android with the missions in progress, the step each one is on and its
  progress; tap it to open Missions. Add it from the Missions settings or the launcher's widget list.
- Missions: **Today**. When more than one mission runs, a card at the top lists the step each one is on; complete it
  right there or open the mission.
- Missions and Tracker: **Send to Tracker** puts the step you are on in your to-do list, due when it should be done.
  Finishing it in Tracker completes the step, and completing the step finishes the task.
- Missions: **statistics** across all missions (steps per week, how long steps take against their plan, missions done
  by their deadline) and **CSV export** of every step (Save on the PC, Share on the phone).
- Missions: **ready-made missions** to start without an AI (run 5 km, read 12 books, language basics, a 30-day habit,
  ship a side project); each opens the import preview to adjust before creating it.
- Notes and Missions **link to each other**: link a note to a mission from the note (or Claude does it), and the
  mission page lists its notes, with Link a note… and New note.

### Fixed
- Missions on Android: the text and icons of the wide buttons were pushed to the top; they are centered now.

## [0.21.0] - 2026-10-03

### Added
- **Missions** (PC and Android): reach a goal one step at a time. Describe the goal and Helm writes a prompt for any AI
  (ChatGPT, Gemini, Claude…); paste its answer and Helm finds the mission in it, shows the phases and steps to check
  (untick the ones you do not want), and creates it. Steps are done in order: the page shows the step you are on, with
  how to tell it is done, its checklist and links; Complete (with a note), Skip and Undo. Every step's start and
  finish dates are kept, the roadmap shows them, and the pace says how far ahead of the plan or behind you are, when
  you should finish at that pace and how that compares with the deadline. Finishing a phase or the whole mission is
  celebrated, with the reward you chose and a summary to copy. Missions sync end-to-end encrypted between your devices.
- Helm tools for Claude: **Claude can make a mission for you** ("make me a mission to pass HSK3 by March"), read your
  missions and progress, and complete the step you are on.

## [0.20.0] - 2026-09-30

### Changed
- Watch Later: videos now **play right on the Watch Later page**, in Helm's window, instead of a window of their own.
  Leaving the page pauses the video (where it was is saved). The mini player opens only from the player's Mini player
  button, and its Back to Helm button (or a double-click on its bar, or Esc) returns the video to the page, carrying on
  where it was.

### Added
- Watch Later: **playback speed** 1×, 1.5×, 2×, 2.5× and 3× (the list above the video, or the speed button of the mini
  player), for YouTube and Facebook videos and downloaded files alike. Helm remembers the speed you picked last.

## [0.19.0] - 2026-09-30

### Added
- Watch Later: **play videos in Helm** (PC). Play opens Helm's player window: YouTube's and Facebook's own players, or
  the downloaded file when there is one (it plays offline). Links inside the player open in the browser; a video
  whose owner does not allow playing outside YouTube, or a private Facebook video, says so and offers the browser.
- **Mini player**: a small player that stays on top of other windows, in the bottom-right corner at first; drag its
  bar to move it, double-click it (or Esc) to go back to the normal window. Helm remembers both positions and which
  one you used last.
- **Carry on where you stopped**, on every device: the place is saved while you watch and synced; the card shows a
  red bar and "stopped at 3:12", and opening a YouTube video in the browser or the phone's YouTube app starts there.
- Videos you watch to about 90 % are marked as watched by themselves.

## [0.18.1] - 2026-09-30

### Changed
- Home: the shortcut-conflicts tile shows a green check when there are none and an amber warning when there are.
- Tracker: every field of the add and edit forms has a label (Person, Amount, Kind, Priority, Repeat, Due date, Time),
  and times read like in Notes ("just now", "5 min ago", "Yesterday", "28 Sep"), updated every minute.
- Notes and Tracker: delete buttons sit apart from the other actions, so they are harder to hit by mistake; small
  badges are easier to read.
- Screen readers name Home's tiles and toggles and each note in the list.

## [0.18.0] - 2026-09-30

### Added
- **Watch Later** (PC and Android): a place for the YouTube and Facebook videos, Shorts and Reels you want to watch
  later, synced end-to-end encrypted like your notes.
  - Save: on the phone, tap Share → **Save to Helm** in YouTube or Facebook (a video link picks Watch Later by itself);
    on PC, paste or drop a link on the page, type `/w <link>` in Quick Capture, or paste it into the command palette.
    What you type after the link becomes the video's note ("why I saved it"). Saving a video twice moves it to the top.
  - The title, channel, length and thumbnail are filled in by themselves (YouTube's own data, Facebook's link preview,
    and yt-dlp on PC). fb.watch and facebook.com/share links are followed to the real video; a Facebook video that
    turns out to be a Reel is filed as one.
  - Filters: To watch, Videos, Shorts & Reels, Watched, by site, and search (accents do not matter). Open plays it in
    the YouTube or Facebook app on the phone, the browser on PC.
  - **Download** (PC): pick the quality first (the ones the video really has, with their size). Helm fetches yt-dlp the
    first time and keeps it up to date; ffmpeg, which YouTube needs for anything but audio, installs from the picker or
    Settings in one click. Two downloads at a time, with progress, and a notification when done.
  - **Download on PC** (Android): pick a quality and your PC downloads the video while Helm runs there; the phone then
    shows "Downloaded on <PC>". Settings: the download folder, requests from the phone, and sign-in cookies from a
    browser for private Facebook videos.

## [0.17.1] - 2026-09-29

0.17.0 was tagged but never published (its release build stopped at a failing test); 0.17.1 is that release with the fix below.

### Fixed
- Helm tools for Claude (MCP) now connect when Helm runs as administrator, as the installed Helm does: Claude Chat's
  chats (and Claude Code started from an administrator terminal) were refused by the pipe's owner check.

### Added
- Sync: **Change passphrase** (General → Sync, PC and Android). Enter the current passphrase, or the recovery key if
  you forgot it, then the new one. Devices already syncing carry on without asking, and the recovery key stays the
  same; a device you add from now on unlocks with the new passphrase.
- Sync: **live updates**. A change made on one device reaches the others within seconds instead of at their next check:
  Helm keeps a light connection to the sync server open (on Android while Helm is in front), and the server says when
  something changed. The General → Sync status shows "live" while it is connected. Without it (an older server, no
  network) Helm checks every 30 seconds or 5 minutes as before.
- Sync: **choose what syncs on each device** (General → Sync → What syncs on this device): untick Notes, Tracker or
  Vault to stop syncing that tool on this device, e.g. the vault on a shared PC. What it already has stays; ticking it
  again downloads the tool's data afresh and sends the changes made here meanwhile.
- **Notes on tasks and debts** (PC and Android): link notes to a task, or to a person in the debt book (their bank
  details, what was agreed…), and a note to tasks and people. The links show as chips on both sides; click one to open
  it in the other tool, × removes the link (nothing is deleted). On a task, the link button offers **New note**, which
  writes a note titled after the task. A repeating task keeps its notes every day. Links sync like everything else.
- Vault: **two-factor codes** (PC and Android). Add a field *One-time code (2FA)* to a login and paste the key the site
  shows when you turn on two-factor sign-in (or the otpauth:// link of its QR code). The card and the item show the
  current 6-digit code with how many seconds it has left; **Code** copies it (through the protected clipboard). The key
  stays hidden. KeePass export writes it where KeePassXC reads it (`otp`).
  Note: an item with a one-time code field cannot be read by Helm 0.16 or older (it is kept, not lost); update every device.
- Tracker: a **calendar** (PC and Android). **Calendar** next to Lists shows the month, or a week, with every task
  and debt that has a due date, from every workspace (or only the chosen one): overdue in red, done crossed out, a
  daily task on its coming days too. Click a day to see what is due, tick or edit it there, or add a task due that day.
  **Export .ics** (PC) or **Share .ics** (Android) makes a calendar file of the open ones for Google Calendar, Outlook or
  a phone; importing it again updates the same events. Timed items get a reminder 15 minutes before.
- **Helm tools for Claude** (MCP, PC): Claude can find, read and write your notes, to-do lists and debt book. Helm's
  own chats get the tools by themselves; for Claude Code in a terminal, Claude Chat's settings show the one line to
  add them (`claude mcp add … Helm.exe --mcp`). Claude asks before each use, **Allow changes** off makes the tools
  read-only, and nothing is deleted for good (notes go to the trash). The vault is never included. Helm has to be
  running; the tools of a tool you turned off are not offered.
- Vault: **autofill on Android**. Choose Helm in Vault settings → Autofill (Android asks to confirm). Sign-in forms in
  apps and browsers then offer the vault's logins for that site; a locked vault opens with the fingerprint or the
  password first. For an app, the login you pick is offered there again next time. The current two-factor code fills a
  code field too. Chrome and other browsers that do not ask autofill services themselves are read in Android's
  compatibility mode. A login is never offered to a look-alike site.
- Vault: **auto-type on Windows**. In a sign-in window press Ctrl+Alt+A (change it in Vault settings): Helm types the
  username, Tab and the password of the login for that site (read from the browser's address bar) or app, or lets you
  pick one. Nothing goes through the clipboard, except the two-factor code, copied for the next step. Optionally it
  presses Enter too.

### Changed
- Sync: deleted items no longer stay on the server for ever. A deletion is kept 90 days, long enough for every device
  to learn about it, then removed, which gives the space back. A device that was away longer downloads everything
  again on its next sync and drops what was deleted meanwhile; a vault that would lose many items that way asks first,
  as for any mass deletion. Old deletions are also forgotten on each device.
- Sync: Vault files go straight between your devices and the storage (Cloudflare R2) instead of through the sync
  server, once the server has its storage keys (see server/sync-worker/README.md). Until then, and if anything goes
  wrong with it, files take the old way.

## [0.16.0] - 2026-09-29

### Added
- Command Palette searches Windows too, below Helm's own results: files and folders (from the Windows Search index,
  the one the Start menu uses), Microsoft Store apps next to the Start menu's, open windows (switch to one), pages of
  Windows Settings ("wifi", "bluetooth", "âm thanh", "cập nhật"…) and, last, "Search the web" (Google, Bing or
  DuckDuckGo). A result from Windows only comes before a note or a task when it matches much better. Each source can
  be turned off in the palette's settings. Everything opens as you, not as administrator.

### Fixed
- Quick Capture (Android): the share dialog follows Helm's theme (light, dark or the phone's setting) with Helm's
  colours; its text and choices were in the wrong colours for the dialog's background.

## [0.15.0] - 2026-09-29

### Added
- Notes (PC and Android): notes that sync across your devices, end-to-end encrypted like the rest of Helm. They save
  as you type; pin a note to keep it on top; search ignores accents ("ghi chu" finds "Ghi chú") and looks inside the
  text. When two devices edit the same note, both versions are kept: the other one arrives as a "(conflict copy)".
  Deleted notes stay in the trash for 30 days. The settings have the sort order, the text size, a fixed-width font,
  and (PC) Export as Markdown.
- Quick Capture (PC and Android): save a note, a task or a debt from anywhere. On PC, Win+Alt+N opens a small box over
  any app; on Android, Share → "Save to Helm" in any app, or the Quick Settings tile. The line under the box says what
  Enter will do. Short forms, in English or Vietnamese:
  - `/t buy milk tomorrow 9h #Home !` a task in the list "Home", due tomorrow at 9:00, high priority (`!!` urgent);
    days and times such as "mai", "thứ 6", "chủ nhật 3h chiều", "15/10", "mon 9:30pm" are read at the end.
  - `/d Nam 200k lunch` Nam owes you, `Nam -200k` you owe Nam, `Nam trả 50k` a repayment.
  - `/n` or nothing: a note (several lines: the first one is the title).
- Command Palette (PC): Alt+Space opens one search box over any app. It finds your notes, open tasks, people in the
  debt book, vault items while the vault is unlocked (titles only), Helm's pages and settings, and the apps in the
  Start menu (they open as you, not as administrator). Text that finds nothing can be saved as a note, task or debt.

### Changed
- Vault: an item picked in the command palette opens with its card expanded.
- Tracker has a new icon: a tick leaving a ring (also its reminder notifications on Android). Every tool icon now
  has the same size and weight.
- Home (PC and Android): the Quick access icons stay in one line when a tool's name takes two lines.

## [0.14.0] - 2026-09-29

### Added
- Vault: file fields: Image (with a preview), Document (any file), Text file (.txt) and Keystore. Add one with
  Add field, then Choose… a file; it is encrypted at once and joins the item when you save (Cancel leaves nothing
  behind). Viewing the item, each file has Open and Save a copy.

### Changed
- Vault: the separate Documents section is gone: files are fields now. Documents attached before show as file fields
  (an Image, Text file, Keystore or Document by their type), so nothing is hidden.
- Note: an item with a file field cannot be read by Helm 0.13 or older (it is kept, not lost); update every device.

## [0.13.0] - 2026-09-29

### Changed
- Vault: the backup warning only shows when none of your devices has backed the vault up for a week. One device with
  a backup folder is enough; the others no longer ask for one.
- Vault: no more reminder to confirm the Emergency Kit in the list (its state is still in the Vault settings).
- Vault: Favorites is the first sub-tab, shown as a star, and the trash the last, shown as a bin. Each card has a star
  to make it a favorite or not with one click (this is not a new version in the item's history).
- Vault: every card has an icon: the item's picture, a login's initial, or its type's symbol (token, note, card…).
- Vault: a new item is shown closed in the list once saved (an edited one stays open).
- Vault: secret fields have an eye next to them while editing too (on Android also for passwords), and the eye shows
  whether the value is visible.

## [0.12.0] - 2026-09-29

### Added
- Tracker: tasks can repeat every day, for ever or for a number of days. Each new day the task is there again (with
  the same due time and subtasks), on every device; days Helm was not opened are skipped. The task shows how many days
  it was done, and the report lists each repeating task with the days done in its period. Deleting a repeating task
  (or setting it to "Does not repeat") stops it.

### Changed
- Tracker widget (Android): the small button shows the number of open items itself, large enough not to be cut,
  instead of a gear with a badge.

## [0.11.0] - 2026-09-28

### Changed
- Vault: a new look. One search box above everything searches every tab (each tab shows how many items match). Two
  tabs, **Credentials** (logins and tokens) and **Other** (Info items), each with its own **New** button, and sub-tabs
  instead of the Show list (All, Logins, Tokens, Favorites, Trash; All, Favorites, Trash in Other).
- Vault: items are cards across the whole width. A login card shows its icon, title, username and password, each with
  Copy; a token card its title and token; an Info card its title and description. Click a card to open its details
  below it, click again to close them.
- Vault: adding and editing happen in a window above the list, with one row per field: type, name, value, remove.
- Vault: Other has one type, **Info**, with the fields you add; cards, identities and documents made before are Info
  items now and keep their fields.

- Tracker debt book: one line per person. Entries for the same name (whatever its case or spacing) add up to one
  balance: **Owes me** adds, **I owe** subtracts, and the new **Repayment** brings the balance back toward 0. A person
  moves to Settled when the balance reaches 0; there is no tick box any more. Click a person to see every change of
  the amount with the balance after it, and to set when it is due (+1 day, +1 week, +1 month, or a date and time);
  click again to close. Amounts are not edited: add a repayment or delete a wrong entry.
- Tracker debt book: amounts get thousands separators while you type, and names already in the book are suggested.
- Tracker: due dates can have a time (hour and minute), for tasks and debts.
- Tracker: tasks can have subtasks, each with its own tick; the task shows how many are done, and finishing the task
  finishes them too.
- Sync: a sync button on every page (next to the search box on Windows, in the app bar on Android) shows whether
  everything is synced, syncing, offline or needs attention; click it to sync now, or to set sync up. While Helm is in
  front it now checks for other devices' changes every 30 seconds (every 5 minutes in the background or tray), and
  right away when you come back to it.
- Tracker widget (Android): sync, + and a shrink button. With nothing to do, or when shrunk, it becomes a small button
  showing how many items are open, on a see-through background; tap it for sync and +. Choose the widget's
  background, its opacity and the text colour in Tracker's settings. The debt book shows one line per person.

### Fixed
- Vault: "Emergency Kit not confirmed" no longer shows on your other devices once you confirmed it on one.

## [0.10.1] - 2026-09-28

### Fixed
- Android: the empty band that could still appear above the title bar right after opening Helm (Android 15 and newer),
  until the screen was turned off and on. Helm now measures the status and navigation bars together with its own
  position, and again shortly after start.

## [0.10.0] - 2026-09-28

### Added
- Vault: **Token** items for API keys and access tokens: one hidden field, shown and copied like a password. Older Helm
  versions list tokens as "cannot be opened" (they keep them) until they are updated.
- Vault: an item's **Type** can be changed while editing, e.g. to turn a token saved as a login into a token. Its fields
  and history are kept.

### Changed
- Vault: the list has two tabs. **Logins & tokens** shows each one with its icon, the hidden password or token and Copy;
  **Other** holds notes, cards, identities, documents and pictures, each with its picture or its type's icon. The Show
  choices and the trash belong to the open tab.
- Vault (PC): click the open item in the list again to close it; the next click opens it again. An item you are
  editing stays open.
- A login without a password no longer shows "No password" in the list.
- Pages start 16 px below the window's title bar instead of right under it.

## [0.9.3] - 2026-09-28

### Fixed
- Vault: the page title, headings and labels were black in the dark theme (hard to read on the dark background).

## [0.9.2] - 2026-09-28

### Fixed
- Opening Helm from the Start menu or the desktop could bring up another copy of Helm running on the PC (for
  example a test build) instead of the installed one, a different one each time. Only the installed Helm answers now.
- Tracker and Vault icons no longer sit on a coloured tile and are the same size as the Claude Chat icon, on the
  PC and on Android.

## [0.9.1] - 2026-09-28

### Fixed
- Tracker's icon was drawn larger than Vault's (and the other tool icons) in the menu, on Home and on its pages.
  It now fills the same square, on the PC and on Android.

## [0.9.0] - 2026-09-28

### Added
- Vault (PC and Android): passwords, secure notes, cards, identities and documents in one encrypted vault.
  - Its own vault password, separate from the sync passphrase, plus a recovery key on a printable Emergency
    Kit. Nothing can be read without one of them, not even by the sync server.
  - Unlock with Windows Hello or a fingerprint; the password is asked again every two weeks (configurable).
    The vault locks after inactivity, when Windows locks, and shortly after the phone app goes to the background.
  - A user guide in Vietnamese inside the PC app (Guide at the top of Vault, also on the first screen), the same
    text as docs/vault-guide.md: the three secrets, setup, backups, restoring, and what to do when things go wrong.
  - Documents up to 256 MB each (the server's limit is adjustable), encrypted on the device and synced in chunks.
  - Nothing is lost by mistake: deleted items stay 30 days in the trash, every edit keeps the previous 10
    versions, edits made on two devices at once are both kept, and a sync that would delete many items is held
    until you decide.
  - Daily encrypted backups into a folder you pick (Google Drive, OneDrive, a USB stick), verified after
    writing. Restore a whole vault on a new device, or bring back deleted items. `helm-vault-restore`, attached
    to every release, opens a backup without Helm, and the vault exports to KeePass (KDBX 4).
  - Copied secrets stay out of the clipboard history and are cleared after 30 seconds; the vault is hidden
    from screenshots and screen sharing.
- Sync: files (blobs) for tools such as Vault, and a guard that holds bulk deletions for review (counted over
  24 hours, so they cannot be spread thin).
- Stronger password check for the vault password and new sync passphrases: common words, names, years and keyboard
  patterns no longer count as strong (for example "Password@2026!!").
- Android tools can now be added (Helm.Core.Android), with the same page layout as on the PC.
- Tools you work in open their content from the menu and Quick access, and their settings from Home → Utilities.
- Tracker (PC and Android, System Tools): lists you keep in workspaces, synced across your devices with Helm Sync.
  - To-do lists (title, priority Low / Normal / High / Urgent, due date, notes), as many as you like, and one debt
    book for everyone (who, how much, owes me or I owe, with running totals; amounts in ₫ by default).
  - The menu and the Quick access tile open your lists; Home → Utilities opens Tracker's settings (workspaces,
    display, CSV export).
  - Open items are sorted by priority, then by your own order (move up and down within a priority).
  - Tick an item and it is marked done and written to the history with the time it was added, started (the Start
    button, or when it was added) and finished. Reopening and deleting are recorded too, and deleted items stay
    in the reports.
  - Report for the last 7, 30 or 90 days or all time: completed and added counts, average and median time to
    finish, working time, share done by the due date, completions per day and by priority. Export every item or
    the whole history as CSV (Save on the PC, Copy on the phone).
  - Android home-screen widget: a workspace's open items; tap a circle to finish one, the title to switch
    workspace, + to open Tracker. Settings → "Add to home screen" places it on launchers that allow it.
  - Due date reminders: once a day (9:00 by default) a notification lists open tasks and debts that are overdue
    or due soon (on the day, or 1–3 days before); click it to open Tracker. On the PC it comes from the tray; on
    Android from a daily alarm, also when Helm is closed and after a restart (Android 13+ asks for permission).

## [0.8.1] - 2026-09-28

### Fixed
- Android: an empty band could appear above the title bar on some starts (Android 15 and newer). The page is now
  moved clear of the status bar exactly once, however Android lays the window out.

## [0.8.0] - 2026-09-28

### Added
- Helm for Android (8.0 or newer): `Helm-android.apk` is attached to every release, with the same Home and
  General pages as on the PC. Tools come per platform; the Android app starts without any, and Claude Chat
  stays PC only.
  - Sync works on the phone too: add it to your account from General → Sync with a device token, then unlock
    with your passphrase. Its keys are kept in the Android Keystore.
  - Updates like on the PC (Stable or Preview): Helm downloads new versions from GitHub in the background,
    checks them, and asks Android to install them when you tap Install update.
  - Light, dark or system theme, shareable log files, and Reset all settings.

## [0.7.0] - 2026-09-27

### Added
- Claude Chat (Advanced): chat with Claude Code in its own Helm window. It uses the Claude Code you already
  have installed and signed in, so there is no API key to set up and nothing extra to pay per message.
  - Work on several projects at once: add folders on the left, open as many chats in each as you like, and
    let them run side by side. Each chat shows whether it is working, waiting for you, finished or stopped
    with an error.
  - Helm notifies you when a chat you are not looking at finishes, needs your permission or fails. Click the
    notification to go straight to that chat.
  - Claude asks before it changes anything: allow once, allow for the rest of the chat, or deny. "For the rest
    of the chat" never writes to your Claude Code settings.
  - Type / for commands and actions (attach or mention a file, clear, export as Markdown, switch model, and
    Claude Code's own commands and skills), and @ to mention a file of the project.
  - Past chats of a folder are one click away (the clock button), and the folders and chats you had open come
    back the next time you open Helm, ready to continue.
  - Replies show formatted text, lists, tables and code. Choose the model per chat and switch it mid-chat.
  - Open it from Quick access on Home, with Win+Alt+C, or from the Claude Chat page, which holds its settings.
- Quick access tiles can now start a tool's main action directly, and tools can show their own logo.

### Fixed
- The icon on a tool's "Enable" card was smaller than the other card icons.

## [0.6.0] - 2026-09-25

### Security
- Stronger passphrase protection: the account passphrase is now protected with Argon2id, which makes
  guessing it far harder. Accounts set up with 0.5.0 are upgraded the next time a device unlocks, or from
  General → Sync → "Strengthen passphrase protection".
- New passphrases need at least 14 characters. Easily guessed ones (repeats, runs like "abcd" or "1234") are
  refused, and the page shows how strong the passphrase is while you type it.
- Removing a device can now change the account key: choose "Remove and change key" and enter your passphrase.
  The removed device can never read anything written afterwards, and you get a new recovery key (the old one
  stops working). Your other devices ask for the passphrase once.
- Synced data stored on this PC is now encrypted as well, with a key that never leaves the device. Existing
  data is encrypted automatically on the first start.
- The sync server now keeps a nightly backup (30 days) and limits repeated invite and sign-in attempts.

## [0.5.0] - 2026-09-25

### Added
- Sync across devices (General → Sync). Your Helm data is kept in step across your PCs and encrypted on the
  device before it leaves: neither the sync server nor the person who invited you can read it.
  - Start with an invite code, which creates your own account. On other devices, use a device token that you
    create under Devices.
  - The first device sets the account passphrase and shows a recovery key once. Keep that key safe: it is the
    only way back in if you forget the passphrase.
  - Shows sync status and storage used, lets you add or remove devices, and turns sync off on one device while
    keeping its data.
  - Syncs when Helm starts, every 5 minutes, and shortly after each change. Changes made offline are sent later.
- No tool uses sync yet; Notes will be the first.

## [0.5.0-preview.1] - 2026-09-25

### Added
- Sync across devices (General → Sync). Your Helm data is kept in step across your PCs and encrypted on the
  device before it leaves: neither the sync server nor the person who invited you can read it.
  - Start with an invite code, which creates your own account. On other devices, use a device token that you
    create under Devices.
  - The first device sets the account passphrase and shows a recovery key once. Keep that key safe: it is the
    only way back in if you forget the passphrase.
  - Shows sync status and storage used, lets you add or remove devices, and turns sync off on one device while
    keeping its data.
  - Syncs when Helm starts, every 5 minutes, and shortly after each change. Changes made offline are sent later.
- No tool uses sync yet. Notes will be the first; this preview is for trying the sync setup itself.

## [0.4.0] - 2026-09-25

### Removed
- The Zones tool. Helm now ships as a clean shell (Home, General, search, tray, auto-update) with no tools yet;
  new tools are planned and will arrive as updates. The Zones code remains in git history (tag v0.3.0) as the
  starting point for a redesigned window-layout tool. Existing zone files in %LOCALAPPDATA%\Helm\settings\zones
  are left untouched.
## [0.3.0] - 2026-09-25

### Changed
- Zones layouts are now fully custom: the built-in templates are gone and you draw zones directly on your
  monitors. Edges snap to other zones and to monitor edges; zones can be split in half. Existing custom grid and
  canvas layouts are converted automatically; a two-column "Layout 1" is created on a fresh install.

### Added
- Layouts across monitors: one layout can cover several monitors and a zone can straddle the boundary between them.
- Several layouts per monitor: give a layout a number and press Ctrl+Win+Alt+1…9 to switch the monitor under the
  mouse to it; the new zones and the layout name are shown briefly.
- Win+PgUp / Win+PgDn activates the previous / next window that shares the focused window's zone.
- Highlight distance setting.

### Fixed
- Editor buttons (Delete / Apply) overlapped on narrow picker panels.
## [0.2.6] - 2026-09-25

### Fixed
- The pin button added an empty row at the top of the menu and shifted every item down; it is now the last
  footer item ("Pin menu" / "Unpin menu") and also shows as an icon in the collapsed strip.
- On narrow content areas, long setting descriptions ran underneath switches, combo boxes and buttons. Setting
  rows now give the control its space first and wrap the text in what remains.
## [0.2.5] - 2026-09-25

### Added
- Auto-hiding navigation menu: it shrinks to a strip of icons and slides out over the page when you hover the
  strip or the Helm icon in the title bar, then hides again when the mouse leaves.
- Pin button at the top of the menu to keep it open next to the page.
- Drag the right edge of the open menu to change its width (220–520 px). Pin state and width are remembered.
## [0.2.4] - 2026-09-25

### Changed
- Helm now focuses on Zones: Always On Top, the Diagnostics page, the Welcome page and the empty tool groups are
  hidden (the code stays and can be re-enabled later).
- Removed the GitHub token setting; the repository is public, so update checks never need one.

### Fixed
- The title-bar and Home icons were a downscaled 256 px image and looked blurry; they now use the icon frame drawn
  for their exact pixel size.
## [0.2.3] - 2026-09-25

### Fixed
- The content background started 24 px to the right of the navigation pane, leaving a strip of pane color;
  the content area now starts right at the pane and the 24 px inset is applied inside each page.
## [0.2.2] - 2026-09-25

### Fixed
- Pages were measured wider than the window, so long tile text (e.g. an update error) pushed the Home content
  past the right edge and clipped it. Pages now always fit the window; long tile text is trimmed with a tooltip.
- Shortcuts and the taskbar kept showing the previous icon after an update or reinstall; Explorer's icon cache is
  refreshed on first run and after every update.
## [0.2.1] - 2026-09-25

### Fixed
- Crash (and system-wide input lag while Windows collected the crash dump) shortly after the first start:
  an unset window position (NaN) could not be written to general.json. Settings writes can no longer
  terminate Helm, and window placement only stores real, finite values.

### Changed
- New app icon: blue and teal windows side by side crossed by a white bar; the installer uses it on a dark tile.
  The tray uses the color icon on both light and dark taskbars.

## [0.2.0] - 2026-09-25

### Added
- Installer and automatic updates (Velopack + GitHub Releases), with Stable and Preview channels.
- General → Updates: check, download progress, release notes, "Restart to update", auto-download and auto-install toggles.
- Live Home update tile and a "Restart to update" tray item.
- Option to delete settings when Helm is uninstalled.

### Changed
- Helm is now manifested `asInvoker` and elevates itself at startup, because Velopack cannot launch
  `requireAdministrator` executables. Helm still always runs as administrator.
- Installs to `%LOCALAPPDATA%\HelmApp`, so settings in `%LOCALAPPDATA%\Helm` survive uninstall and reinstall.

## [0.1.0] - 2026-09-25

### Added
- Fluent shell modelled on PowerToys Settings: Home, General, title-bar search, tray, single instance.
- Zones: templates, custom grid/canvas layouts, per-monitor editor, Shift+drag snapping, Win+Arrow override.
- Always On Top: Win+Ctrl+T pinning with a colored border and pinned-window list.
