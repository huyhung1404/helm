# HANDOFF Helm

Updated 2026-12-09 19:00, packed on the work PC, session "Review: design, Gallery demo, SDK 1.3, P1 (Claude's reports
in a Helm tab)". Sessions still to pack: none known (other sessions of 2026-12-08/09 left their work on main and the
branches below; their memory notes are summed up in §2).
For Claude (skill handoff; the user reads it with `compact-skill dịch`). New machine: read all of this, then CLAUDE.md,
`docs/review-tool.md` and `.claude/skills/helm-ui-ux/SKILL.md` (before any UI work).

## 1. Last message (verbatim)
> đóng gói

State: done (this file). The message before it, still waiting for Anh's choice (Claude's words, Vietnamese):
> Anh muốn làm tiếp phần nào trước: gõ câu trả lời vào session qua Workspace, P1.5, hay chuẩn bị phát hành?

## 2. State
- Helm released: **v0.108.0** (tag `v0.108.0`; origin/main = origin/develop = 7073615 after it). Tool packages:
  Keyboard `tool/keyboard/v0.1.4` (memory: 0.1.4 tagged and stable in one run; the 0.1.3 run must be rejected).
- Local **main is 3 commits ahead of origin/main** (other sessions, unreleased; pushed with this file if the push was
  allowed, see §4): 64cdbe5 Flow fewer buttons + sample data in developer mode; 905965e developer mode takes a tool's
  folder and builds its tool.json project; acfb4ee a removed tool the index no longer offers leaves General → Tools.
- Flow tool: on main, tag `tool/flow/v0.1.0` not made yet.
- **Review** (this session), branch `feat/review-tool` (pushed, from main 64cdbe5, not merged):
  - 5511e35 design `docs/review-tool.md` + Gallery demo (Review · Report / Pictures / Picture viewer / Plan / Saved /
    Close / Questions / Own window / Settings / Empty).
  - 78b09fd **SDK 1.3** (needs a Helm release before any tool uses it): IToolStorage, IToolBlobs + ToolBlob +
    ToolCollectionOptions.BlobReferences, IToolNavigation, IToolWindows (PC), IToolWebView (WebView2 / Android
    WebView); `SyncFork.Blobs`; docs/tool-packages.md "SDK 1.3". Tests: tests/Helm.Tests/Tools/ToolSdk13Tests.cs.
  - 17ea0fa **Review P1** (tools/Review, tool.json id `review` 0.1.0): inbox `~/.helm/review/inbox/<project>/<item>/`
    (report.md, questions.md, files, `.ready` last; dev builds use `inbox-dev`), import with link/limit checks and
    pictures fetched by path (moved from Temp/tmp/McpShots), items on disk, 7-day sweep, settings, answer file
    `<item>.answer.md`, MCP `review_wait` / `review_list`, HTML in WebView2. Skill draft `tools/Review/SKILL.md`.
  - Checked: Helm.Tests 1697 pass, Helm.Ui.Tests 188 pass, Review tests 24 pass; a test Helm (scratch data, only Review
    on) imported a dropped folder, opened the tab by itself, showed a page in WebView2 (network blocked) and wrote the
    answer file. Android app (Debug, private SDK) builds on feat/review-tool (checked at packing); not run on a
    phone.

## 3. Open
- Waiting for Anh: the choice in §1 (Workspace typing / P1.5 sync / release). Also, from earlier sessions: approve
  pending release runs in Actions; hand tests of v0.10x by Anh.
- Review, not done:
  - answer typed into the waiting Claude session (Workspace's path to send to a session: not checked yet);
  - P1.5: saved items synced (record `review.saved` + IToolBlobs), files downloaded on open;
  - the elevated path (`ElevatedFileAccess`, AccessCheck with the linked token) never ran elevated (test Helm used
    `--no-elevate`);
  - release order: Helm release with SDK 1.3 → tag `tool/review/v0.1.0` → publish the skill `helm-review` on Skill Hub
    from `tools/Review/SKILL.md`.
- Known: CI has no API-compat check of Helm.Sdk (docs say it should); UI Automation cannot see Avalonia controls drawn
  after a NativeControlHost (WebView2) while it is shown.

## 4. Stores
- Repo `huyhung1404/helm` (public).
  - Work PC: `C:\Project\Helm` (branch feat/review-tool / main), `C:\Project\Helm-develop` (develop); worktrees in
    C:\tmp (helm-b6, helm-b7, helm-h4cd, helm-rel, hfix, hkbd, hpkg, hsdk, hupd, hwov): all clean, all branches pushed
    or merged.
  - Home PC: `F:\Helm\helm*` (pull).
- Pushed at packing: feat/review-tool, ci/test-diagnostics (5ca000f), spike/tool-packages (9fc3f12…), fix/wallet-money-bugs
  (1371e01, "money fixes for B7/B8, held for discussion").
- Not pushed:
  - `feat/screen-link`, `spike/mirror-m0`: kept local on purpose (Screen Link removed by Anh);
  - stash `stash@{0}` (habits streak reminder, already in develop 0207be6): not dropped;
  - empty junk file `C:\Project\Helm\VocabStyles.axaml` (0 bytes, untracked);
  - test scratch under `%TEMP%\claude\s\684453116416\scratchpad` (screenshots, test Helm data): throwaway.

## 5. Rules and lessons not in the repo
- Reply to Anh in Vietnamese (Anh/em); his name is Hùng.
- Ask Anh before working on disabled/hidden code (unregistered tool, hidden page).
- UI changes: demo in Helm.Gallery first (CLAUDE.md), wait for Anh's OK, then code. Anh may have the Gallery open (it
  locks bin\Debug DLLs): build shots elsewhere with `dotnet build src/Helm.Gallery -o <scratch>` and run
  `<scratch>\Helm.Gallery.exe --shot <dir> --only "Review ·"`.
- Review decisions (Anh, 2026-12-09) are in docs/review-tool.md "Decided"; the folder format is the contract (add-only),
  Helm owns all drawing, the chat says only "Đã đẩy lên Review.".
- Test Helm for a tool package: pack with `dotnet src/Helm.ToolPack/bin/Debug/net8.0/helm-toolpack.dll pack --dir
  <tool bin> --entry <dll> --platform windows --version <v> --key scripts/tool-signing/private.pem --out
  <data>/tool-packages/inbox/<id>.zip`; write `<data>/settings/general.json` with EnabledModules false for habits,
  missions, notes, novel-reader, quick-capture, scratch, ssh, tracker, vault, vocab, wallet, window-zones, flow,
  keyboard, auto-type and true for the tool; set `HELM_CLAUDE_SETTINGS` to a scratch file; start
  `Helm.exe --no-elevate --allow-multiple --data-dir <data> --test-offscreen` minimized; look only with PrintWindow on
  its own window; drive with UI Automation (no focus); stop it after.
- Shell quirks: text with backslashes or `\n` sent through Bash heredocs/python -c gets its escapes collapsed: write C#
  with the Write/Edit tools. Windows PowerShell 5.1 mangles non-ASCII in inline scripts: match UIA names by their ASCII
  part.
- Never touch the installed Helm (two Helm.exe processes); Anh checks UI by eye himself.
- A phone may be attached over adb (Anh's Nubia): never install a dev build on it.
- Bugs come through Helm's MCP (`bugs_list`, `bug_get`, …): claim before fixing, resolve with cause + fix in Vietnamese.
- Avalonia 12: `TopLevel.AutoSafeAreaPadding` defaults to true; headless tests draw only on change; `DispatcherTimer`
  does not fire in headless `RunJobs`; transition strings in Setters do nothing; theme brushes in code: bind with
  `control.GetResourceObservable(key)` (FindResource returns UnsetValue for theme dictionaries).
- Local SDK 10.0.301 fails restore with NU1903 under -warnaserror: build with `-p:NuGetAudit=false`.
- Android builds only with the private SDK: `%LOCALAPPDATA%\HelmDev\dotnet\dotnet.exe build src\Helm.App.Android
  -p:AndroidSdkDirectory=%LOCALAPPDATA%\HelmDev\android-sdk -p:JavaSdkDirectory=%LOCALAPPDATA%\HelmDev\jdk`
  (JAVA_HOME the same). The system dotnet says "workload android missing": that is expected.
- Release flow: bump `Directory.Build.props`; CHANGELOG `[Unreleased]` → `[X.Y.Z] - date`; commit `chore: release
  vX.Y.Z`; fast-forward main + develop, tag, push; the Release run waits for Anh's approval. Push/release only when Anh
  says; main/develop/v* are protected (only Anh's account; the classifier may deny a push: then hand Anh the commands).
  Tool packages: tag `tool/<id>/v<version>` (tool-release.yml), never a Helm release.
- No `gh` on the work PC: read runs with `curl https://api.github.com/repos/huyhung1404/helm/actions/runs`.
- PowerShell edits: `Get-Content -Raw` corrupts UTF-8 without BOM; edit with Python or `[IO.File]::ReadAllText(p, UTF8)`.

## 6. Checks on a new machine
- `git fetch && git switch feat/review-tool && git pull` → HEAD 17ea0fa "feat(review): P1…".
- `dotnet test tools/Review/Helm.Tools.Review.Tests -p:NuGetAudit=false` → 24 passed.
- `dotnet test tests/Helm.Tests --filter FullyQualifiedName~Helm.Tests.Tools -p:NuGetAudit=false` → all pass
  (ToolSdk13Tests among them).
- Android (private SDK command in §5) on feat/review-tool → builds (SDK 1.3's `ToolWebPageHost` on Android).
- `scripts\gallery.cmd Review` → 10 Review pages.
