# HANDOFF Helm

Updated 2026-12-09 21:30, packed on the home PC (`F:\Helm\helm`), session "Review: v0.1.1 stable (answer back by
review_wait, one page, right bar, Khác, note box, multi-select) + Helm v0.110.0 (MCP fix)". Sessions still to pack: none
known.
For Claude (skill handoff; the user reads it with `compact-skill dịch`). New machine: read all of this, then CLAUDE.md,
`docs/review-tool.md` and `.claude/skills/helm-ui-ux/SKILL.md` (before any UI work).

## 1. Last message (verbatim)
> đã lên hết, đóng gói

State: done. Anh approved both release runs and published skill `helm-review` v6 on Skill Hub. Nothing waits for Anh.

## 2. State
- Helm **v0.110.0** released: origin/main = origin/develop = 3718903 "chore: release v0.110.0, Review 0.1.1 (stable)"
  (+ this file's commit on both). v0.110.0 fix (c64b835, `src/Helm.ToolHost/ToolMcp.cs`): an MCP connection made before
  a tool was updated or rebuilt in developer mode now calls the tool version in use now (before: `review_list` empty,
  `review_wait` waiting forever after a rebuild until `/mcp` reconnect).
- Tool packages: Review `tool/review/v0.1.1` (stable in one run, `"channel": "stable"` in tool.json); Keyboard
  `tool/keyboard/v0.1.4` stable; Flow: no tag yet.
- Skill Hub `helm-review` v6 published (source: `tools/Review/SKILL.md`, keep both the same): on by itself when
  `%USERPROFILE%/.helm/review/` exists; folder `<yyyy-MM-dd-HHmm>-<slug>-<4 random chars>`; with questions Claude
  calls `review_wait(project, item, 600)` again and again up to 30 min, then ends the turn (clipboard fallback).
- Just done this session (all on main/develop):
  - 0e1e248 skill on by itself; a634cb5 one page, no first-run card; 795f9bc empty page = one centred card;
  - ff4325d report fills the view, questions in a right bar when the view is ≥ 1040 wide, quieter choices;
  - 1fbe91c every question with choices gets "Khác" (opens a box);
  - a62834e Shift/Ctrl multi-select with Lưu/Đóng on all; "Đã chép lời nhắn vào clipboard" notice only when no session
    waits (ReviewService counts `review_wait` callers per source); segment labels centred in Cài đặt;
  - f9e4c2b skill/docs plan A; ced9192 one optional "Ghi chú thêm" box under the questions (in the answer file, the
    message and `review_wait` as `note`), Enter sends, Shift+Enter new line.
  - Tested end to end in a Claude session on this PC: two items answered in Review reached `review_wait` by themselves.
  - Review tests 31 pass; Helm.App Release `-warnaserror` builds.

## 3. Open
- Waiting for Anh: nothing.
- Review, not done (docs/review-tool.md "P1 as built" → "Not yet"):
  - P1.5: saved items synced (record `review.saved` + IToolBlobs), files downloaded on open;
  - Android Review: not built/run on a phone;
  - the elevated path (`ElevatedFileAccess`) never ran elevated.
- Ask Anh before: deleting the stale branch `origin/feat/review-tool` (17ea0fa, already merged); switching off
  developer mode for Review on this home PC (it reads `inbox-dev/`, while the skill writes `inbox/`: real sessions'
  items show only in the installed Review).
- Known: CI has no API-compat check of Helm.Sdk; UI Automation cannot see Avalonia controls drawn after a
  NativeControlHost (WebView2) while it is shown.

## 4. Stores
- Repo `huyhung1404/helm` (public).
  - Home PC: `F:\Helm\helm` (develop), worktrees `F:\Helm\helm-bugs` (feat/bug-reports), `F:\Helm\helm-home`
    (fix/wide-layout), `F:\Helm\helm-keyboard` (feat/helm-keyboard): all clean, every commit on origin. Folders
    outside git in `F:\Helm` (demos, novel-reader-test, novel_output, scrapers): unchanged this session.
  - Work PC: `C:\Project\Helm`, `C:\Project\Helm-develop`; worktrees in C:\tmp (helm-b6, helm-b7, helm-h4cd, helm-rel,
    hfix, hkbd, hpkg, hsdk, hupd, hwov): clean at the last packing there.
- Not pushed (work PC, unchanged since the last packing): `feat/screen-link`, `spike/mirror-m0` (kept local on purpose,
  Screen Link removed by Anh); stash `stash@{0}` (habits streak reminder, already in develop 0207be6: not dropped);
  empty junk file `C:\Project\Helm\VocabStyles.axaml`.
- Scratch (throwaway): `%TEMP%\claude\s\977479961606\scratchpad` on the home PC (Gallery builds, shots).

## 5. Rules and lessons not in the repo
- Reply to Anh in Vietnamese (Anh/em); his name is Hùng.
- The HANDOFF lives on main: read `origin/main:HANDOFF.md`, not a stale develop copy.
- Ask Anh before working on disabled/hidden code (unregistered tool, hidden page).
- UI changes: read `.claude/skills/helm-ui-ux/SKILL.md`, demo in Helm.Gallery first, wait for Anh's OK, then code.
  Anh may have the Gallery open (it locks bin\Debug DLLs): build shots elsewhere with
  `dotnet build src/Helm.Gallery -p:NuGetAudit=false -o <scratch>/gal` and run
  `<scratch>/gal/Helm.Gallery.exe --shot <dir> --only "Review · <page>"`. A Gallery shot cuts what is below the fold:
  `REVIEW_SHOT=<dir> dotnet test tools/Review/Helm.Tools.Review.Tests --filter FullyQualifiedName~Waiting_questions_open`
  saves headless frames of the item view, the questions bar scrolled to its end too.
- "Chuyển máy này sang bản develop, test xong thì mới release" (Anh, 09/12): work goes to develop locally; push and
  release only when Anh says so after his own test.
- Testing Review with a live Claude session: with Review in developer mode, drop items in
  `%USERPROFILE%/.helm/review/inbox-dev/<project>/<folder>/`; check `review_list` shows the item before calling
  `review_wait` (empty list = the MCP connection is on another tool instance).
- Review decisions (Anh, 2026-12-09) are in docs/review-tool.md; the folder format is the contract (add-only), Helm owns
  all drawing, the chat says only "Đã đẩy lên Review.". Every question must be answered; "Khác" and "Ghi chú thêm" are
  Helm's, never written by Claude.
- Test Helm for a tool package: pack with `dotnet src/Helm.ToolPack/bin/Debug/net8.0/helm-toolpack.dll pack --dir
  <tool bin> --entry <dll> --platform windows --version <v> --key scripts/tool-signing/private.pem --out
  <data>/tool-packages/inbox/<id>.zip`; write `<data>/settings/general.json` with EnabledModules false for habits,
  missions, notes, novel-reader, quick-capture, scratch, ssh, tracker, vault, vocab, wallet, window-zones, flow,
  keyboard, auto-type and true for the tool; set `HELM_CLAUDE_SETTINGS` to a scratch file; start
  `Helm.exe --no-elevate --allow-multiple --data-dir <data> --test-offscreen` minimized; look only with PrintWindow on
  its own window; drive with UI Automation (no focus); stop it after.
- Shell quirks: text with backslashes or `\n` sent through Bash heredocs/python -c gets its escapes collapsed: write C#
  with the Write/Edit tools. Source files are CRLF: scripted replacements must normalise `\r\n` first (Node works; no
  python on the home PC). Windows PowerShell 5.1 mangles non-ASCII in inline scripts and has script execution off.
- Never touch the installed Helm (two Helm.exe processes); Anh checks UI by eye himself.
- A phone may be attached over adb (Anh's Nubia): never install a dev build on it.
- Bugs come through Helm's MCP (`bugs_list`, `bug_get`, …): claim before fixing, resolve with cause + fix in Vietnamese.
- Avalonia 12: Button Click runs before its Command; a `glass` Border has Padding 16,14 by default; the theme's
  `RadioButton.seg` template ignores HorizontalContentAlignment (style `/template/ ContentPresenter` instead);
  `TopLevel.AutoSafeAreaPadding` defaults to true; headless tests draw only on change; `DispatcherTimer` does not fire
  in headless `RunJobs`; transition strings in Setters do nothing; theme brushes in code: bind with
  `control.GetResourceObservable(key)`.
- Local SDK 10.0.301 fails restore with NU1903 under -warnaserror: build with `-p:NuGetAudit=false`.
- Android builds only with the private SDK: `%LOCALAPPDATA%\HelmDev\dotnet\dotnet.exe build src\Helm.App.Android
  -p:AndroidSdkDirectory=%LOCALAPPDATA%\HelmDev\android-sdk -p:JavaSdkDirectory=%LOCALAPPDATA%\HelmDev\jdk`
  (JAVA_HOME the same). The system dotnet says "workload android missing": that is expected.
- Release flow: bump `Directory.Build.props`; CHANGELOG `[X.Y.Z] - date` on top; commit `chore: release vX.Y.Z`;
  `git push origin develop develop:main vX.Y.Z` (+ `tool/<id>/v<ver>` for a tool; `"channel": "stable"` in tool.json
  skips preview); runs wait for Anh's approval (links: …/actions/workflows/release.yml, …/tool-release.yml). Push may
  print "Cannot create ref due to creations being restricted" and still create the tags: check with `git ls-remote`.
  Push/release only when Anh says; main/develop/v* are protected.
- No `gh` on either PC: read runs with `curl https://api.github.com/repos/huyhung1404/helm/actions/runs`.
- PowerShell edits: `Get-Content -Raw` corrupts UTF-8 without BOM; edit with the Edit tool or Node.

## 6. Checks on a new machine
- `git fetch && git switch develop && git pull --ff-only` → develop = main, top commit "docs: handoff …" on 3718903.
- `dotnet test tools/Review/Helm.Tools.Review.Tests -p:NuGetAudit=false` → 31 passed.
- Installed Helm (Anh's): Cài đặt → About shows 0.110.0; General → Tools lists Review 0.1.1.
- `skill_load("helm-review")` on Skill Hub → v6 (mentions "Ghi chú thêm" and the 30-minute `review_wait`).
