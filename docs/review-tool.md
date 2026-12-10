# Review: Claude's results to look at, in a Helm tab

Status: design, 2026-12-09, decisions below. Gallery demo built (see the end); the tool itself not yet. A tool package (`tools/Review/`, id `review`), built in developer mode first.

## Why

A Claude Code session ends with a report that names files on the PC: screenshots
(`C:\Project\QDC\...\Temp\McpShots\props\lv24_b_fridge.png`), sometimes an HTML page, a long Markdown text, and a
question ("Anh bảo thì em commit..."). Today Hùng copies each path by hand to open it, the files are temporary but stay
in the project's folders when he forgets them, and his answer goes back by typing in the chat.

Review gives that report one place: Claude sends the text, the pictures and the pages to Helm over MCP, they open in
the **Review** tab, Hùng reads and answers there, and what he did not keep is deleted when he closes it.

## Decided (Hùng, 2026-12-09)

- The tab is **Review** (tool id `review`, MCP `review_*`).
- When Claude shows an item, **the Review tab opens at once** (Helm in front, the item selected); no click needed.
- **On by itself** (Hùng, 2026-12-09, replaces "opt-in per chat"): the skill `helm-review` is in Skill Hub's core
  catalog, so every chat loads it when a result needs Review (pictures, HTML, a long report, a plan, a question).
  Short answers stay in the chat; "tắt review" keeps one chat in the chat.
- **Only saved items sync** (end-to-end encrypted, files as blobs); Tạm items stay on the PC that made them. Hùng can
  open the storage folder in Explorer. **PC first**; the phone later.
- A Tạm item untouched for **7 days** is deleted by the device that holds it (Tạm items exist on one device only).
- **One tab per project** (the repo folder the Claude session runs in): items of the same project share a tab; a new
  item opens its project's tab.
- **As few tokens as possible** (see *Token budget*).

## What Hùng sees

- **Claude's questions** sit behind a small button in the bottom-right corner ("Claude hỏi · 3", "Đã trả lời"). It
  opens a panel **docked under the report** (never over it, Hùng 2026-12-09: he reads the report while answering), at
  most half of the item's height and scrolling inside, with every question in full, its explanation, its choices and
  a note, and one "Gửi cho Claude" for all; ⌄ folds it back into the button.
- **Text size** (Cài đặt → Cỡ chữ: Nhỏ / Vừa / Lớn / Rất lớn): the report's and the questions' text; headings and code
  follow it.
- **Own window** (setting "Khi Claude gửi bản mới: Tab Review / Cửa sổ riêng", Hùng 2026-12-09): a new item opens in
  a window of its own with only that report (the same view as in the tab, without the list); ⧉ on any item pops it
  out, and its window has "Mở trong tab Review". The window follows the item (an answer, a new round) and closes when
  the item is closed or deleted. PC only: a phone has no windows, so the option and ⧉ are hidden there.
- **The Review tab opens** with the new item selected, Helm brought in front (Windows: also when Helm was minimised
  to the tray). If Hùng is typing in another window, Windows may only flash Helm's taskbar button instead of taking
  the focus: that is the OS's focus rule, and the item is still selected when he switches.
- **The Review tab** (wide = PC):

```
┌ Review ─────────────┬──────────────────────────────────────────────────────────┐
│ ● #1730/#1786 fix   │ #1730 + #1786 · QDC_Android · 14:32        [Lưu] [Đóng] │
│   QDC · 5 ảnh · Tạm │ ┌ Báo cáo ┬ Ảnh (5) ┬ tutorial.html ┐                   │
│   Plan Flow P5      │ │ ## #1730 – Viền nút Play                              │
│   Helm · Đã lưu     │ │ Nguyên nhân thật: ...                                  │
│                     │ │ [ảnh 3_step_play.png, inline, click = xem lớn]         │
│                     │ │ ## #1786 – Tủ lạnh ...                                 │
│                     │ └───────────────────────────────────────────────────────│
│                     │ Claude hỏi: Commit lên build_2026_w49 và build 1.125.x? │
│                     │ [Đồng ý] [Sửa lại] [Thôi]   Ghi chú: [.............]  │
│                     │                                       [Gửi cho Claude]  │
└─────────────────────┴──────────────────────────────────────────────────────────┘
```

- **Báo cáo**: the Markdown, rendered; `![](lv24_b_fridge.png)` shows the picture inline, at reading width.
- **Ảnh (n)**: thumbnails; one opens a viewer (fit / 100 %, zoom with the wheel, drag to pan, ← → for the next,
  Esc to close).
- **One tab per HTML page**: the page itself, scrollable and clickable, in an embedded web view.
- **Other files** (text, JSON, log): shown as text with a copy button. More kinds later (see Plan).
- **Answer bar** (only when Claude asked): Claude's question, its choices as radio rows plus "Khác" (Hùng,
  2026-12-09: every question with choices has it; picking it opens a box for his own answer, the only text box of a
  question with choices), "Gửi cho Claude". Wide views show it as a bar on the right of the report. The answer stays
  on the item ("Đã trả lời: Đồng ý · 14:40").
- Narrow (phone layout of the same view): list, then the item full screen, tabs as a segmented bar. On the phone
  itself only from P3.

### Temporary by default

- Every item comes in **Tạm**. The header has **Lưu** (keep it: moves to "Đã lưu") and **Đóng**.
- **Đóng** on a Tạm item asks: "Bản duyệt này chưa lưu. Đóng sẽ xoá 5 ảnh, 1 trang HTML (3,2 MB) và không lấy lại
  được. [Lưu] [Xoá] [Huỷ]", with "Không hỏi lại" (then Đóng deletes at once; the setting turns the question back on).
- A Tạm item left open survives a Helm restart (Helm can crash, Hùng can be away), but one **untouched for 7 days** is
  deleted at start, with one notification "Đã xoá 3 bản duyệt tạm cũ". Saved items are kept until deleted by hand.
- The list footer shows the space used ("Tạm 12 MB · Đã lưu 40 MB") and **Mở thư mục**: Explorer on the storage
  folder (`<data>/tools/review/`, `items/` for Tạm, `saved/` for saved ones, one folder per item named
  `<date> <title>`). An item's ⋯ menu also has "Mở thư mục" for its own folder.

### Sync: saved items only

- **Tạm**: never synced, on the device that made it only.
- **Lưu**: the item (title, project, body, answers, file list) becomes a record in the synced collection
  `review.saved`; each file is uploaded as a blob (encrypted on the device, as Vault documents). The record is pushed
  only after its blobs are committed, so another device never sees an item without its files.
- Another PC lists saved items at once and downloads an item's files when it is opened (then keeps them).
- Deleting a saved item deletes its record and its blobs (blobs go to the server's trash, as Vault's).
- Large items count against the sync quota: Lưu shows the size first when it is over 50 MB.

## How Claude sends it: a folder Helm reads

Claude does not build a page and does not call a tool to show one. It **writes its results into a folder**; Helm
watches the folder, reads what is there and builds the page itself. The folder is the whole interface: any agent (or
a script) that can write files can use Review, with or without Helm running at that moment.

### The inbox

One fixed folder per user, the same whatever Helm's data folder is: `%USERPROFILE%/.helm/review/inbox/`
(`~/.helm/review/inbox/` elsewhere). One item = one sub-folder:

```
inbox/
  QDC_Android/                     ← the project = the tab
    2026-12-09-1648-play-fridge/   ← one item (any name; date first keeps them in order)
      report.md                    ← the report (front matter: title)
      questions.md                 ← Claude's questions, when there are any
      3_step_play.png              ← pictures, drawn where report.md names them
      lv24_b_fridge.png
      build.log                    ← any other file: its own tab, by extension
      .ready                       ← written LAST, empty: "finished, take it"
```

`report.md`:

```markdown
---
title: "#1730 viền nút Play · #1786 tủ lạnh"
---
Em đã sửa #1730 và cả 3 trường hợp của #1786 ...

Ảnh bước Play, viền đã sạch: C:\Project\QDC\QDC_Android\Temp\McpShots\prebooster_tut\3_step_play.png
```

`questions.md` (Hùng, 2026-12-09: questions in a file of their own, as many as needed, as long as needed):

```markdown
## Commit lên build_2026_w49 rồi build 1.125.x mới?

Kèm shader HotPot/UI/UnmaskCutout, material UIUnmaskCutout.mat và 3 prefab. Sau đó chuyển #1730 và #1786 sang fixing.

- Commit + build
- Chỉ commit
- Sửa lại

## Lv33 né shipper chưa test được bằng hình: thử thế nào?

Probe không gọi được shipper thật ra màn: Anh chơi thử, hay em viết thêm cheat gọi shipper?
```

Each `## ` heading is a question; the lines under it explain it; its `- ` lines are the choices. A question without
choices is answered in words. Hùng answers every question, then sends them together.

Everything is optional except `report.md`'s text: no `title` → the first heading; no `questions.md` → nothing to answer;
pictures not named in the report still show under Ảnh; no project folder (the item directly in `inbox/`) → tab "Khác".

### Pictures: a path is enough (Hùng, 2026-12-09)

Claude writes the report as it would for the chat, picture paths and all ("Ảnh: C:\...\lv24_b_fridge.png", or a
name beside another picture: "lv20_b_fridge.png cùng thư mục"). No markup: Helm finds every picture path or name in
the text, shows it as its file name there, and draws the picture after that paragraph (once per report).

At import Helm brings those pictures into the item's folder:

- read **with the user's rights, not Helm's** (the elevated Helm opens them under the session's non-elevated linked
  token), so a path cannot reach a file the user could not open;
- **moved** when they sit in a temporary folder (a `Temp`, `tmp` or `McpShots` folder anywhere in the path, or the
  system temp folder), so nothing is left behind; **copied** otherwise (a picture in the project's own files stays);
- a name with no folder is looked up beside the pictures already found, then in the item folder.

`![caption](path)` still works when Claude wants a caption.

### The format is fixed, the drawing is Helm's (Hùng, 2026-12-09)

The folder is the page's source, like an HTML file without the HTML: what Claude writes is **content only** (the
folder layout, `report.md` with its front matter, picture paths, other files, `.ready`). **How it looks is decided by
Helm alone**: Hùng can change Review's drawing (pictures side by side, a gallery, a plan as a checklist, a log with
its errors highlighted) in a Helm update, and every report, old or new, is drawn the new way. It costs no tokens and
needs no change in what Claude writes.

When Helm learns to read something new (a front-matter key, a kind of line such as `- [ ]` steps to tick, a new file
kind), the format grows **add-only**, like the SDK: old folders keep working. The skill says how to write for what
Helm understands, so it changes **in the same change** as the reader: the skill's text lives beside the reader in the
repo (`tools/Review/SKILL.md`) and is pushed to Skill Hub (`helm-review`) with that release.

### What Helm does with it

1. Sees `.ready` appear (a file watcher, plus a scan at start for what came while Helm was off).
2. Checks the item: no reparse points or links anywhere (a junction could point the elevated Helm at another
   user's files), at most 50 files and 200 MB, names it knows how to show.
3. **Moves the folder into its own store** (`<data>/tools/review/items/<id>/`) and deletes it from the inbox: nothing
   is left behind, and the 7-day sweep, Lưu and sync apply from there.
4. Opens the Review tab on the item's project.

A second round after a fix: the same item folder name again with a new `report.md` (or only a short one: "Lần 2:
viền đã sạch") and the new pictures; Helm adds it to the existing item (same project + folder name), keeps the first
answer as history, and pictures with the same name replace the old ones.

### The answer back

When Hùng answers, Helm:

- writes `inbox/<project>/<item>.answer.md` (one line: the choice, then the note), so the agent can read it with
  one small file read; Helm deletes it after a day or when the item is closed;
- hands it to the session that waits on `review_wait` for that item, if one does: nothing else happens;
- otherwise copies a short message to the clipboard (`ReviewPrompt`): `Review "<title>" (<project>/<folder>) — Anh đã
  trả lời:` then one `- <question>: <reply>` line per question, and says so in a notice at the bottom. Hùng pastes it
  into the Claude session; the questions panel has "Chép lại lời nhắn" for a second copy.

How the session gets it (Hùng, 2026-12-09, plan A): with questions, the skill calls `review_wait` again and again
(600 s each) for up to 30 minutes after `.ready`, so the answer reaches Claude by itself; after that it ends the turn
and the clipboard is the way back. Each folder name ends in 4 random characters, so two sessions on the same project
in the same minute never share a folder (`review_wait` matches the folder exactly).

MCP shrinks to what a folder cannot do: `review_wait(item, timeout_s)` (waits for the answer without polling the
file) and `review_list`. No `review_show`, no `review_new`.

### Why a folder

- **Fewest tokens**: Claude writes `report.md` once (the same words it would write in the chat) and nothing else: no
  page structure, no markup for pictures, no tool schema, no HTML.
- **No garbage**: temporary pictures are moved into the item, and Helm takes the item folder out of the inbox.
- **Security**: the elevated Helm refuses links in the inbox, and opens a picture path only with the user's own rights.
- **Simple for every agent**: Claude Code, a script, another AI: write files, then `.ready`.

### HTML pages

An HTML page runs in a web view that maps **only the item's folder** to a private host (`https://review.helm/`), with
no access to Helm or to other files. Network: off by default (a page needing a CDN shows "Trang này cần mạng
[Cho phép]"). Links leaving the page open in the browser.

### The Skill Hub skill: `helm-review`

The rules for *when* and *how* belong in a skill, not in the tool descriptions (as for Flow):

- **On by itself**, catalog `core` on Skill Hub (its description names the cases, so Claude loads it unasked), when
  Review is installed (`~/.helm/review/` exists). Every result with pictures, an HTML page, a long report, a plan to
  approve, or a question Hùng must decide goes to Review; short plain answers stay in the chat. "tắt review" keeps
  that chat in the chat until "gửi lên Review".
- Steps: write `inbox/<project>/<date>-<slug>/report.md` (front matter `title`, `ask`, `choices` when there is a
  question; then the report as for the chat, picture paths included) → write `.ready` → the chat gets exactly
  **"Đã đẩy lên Review."** and nothing else (no summary, no paths) → no questions: end the turn; questions: `review_wait` up to 30 minutes, then end the turn (the answer comes back
  pasted into the session, or read `<item>.answer.md`).
- After the answer: act on the choice and the note; when re-checking, write the same item folder again.
- No Helm MCP (another machine): fall back to today's report, paths included.

## Token budget

Moving the report from the chat into Helm saves nothing by itself: Claude writes the same words either way,
and what it writes stays in the context like chat text. What costs tokens, and what Review does about it:

| Cost | Rule |
|---|---|
| Writing the report twice (chat + Helm) | The report goes **only** to Review; the chat says "Đã đẩy lên Review." and nothing more. |
| HTML/CSS written by Claude (thousands of tokens) | Claude writes **Markdown only**; Helm draws the rich parts: pictures side by side (several `![](…)` on one line), a plan as a checklist Hùng ticks (`- [ ]`), tables, callouts. An HTML tab is for a page that **already exists** as a file (a tool made it), never for dressing a report. |
| Sending pictures | Only their paths, inside the report's own sentences; Helm fetches them. |
| The page's structure | Not written by Claude: the folder **is** the structure (report.md, pictures, other files → tabs); Helm builds the page. |
| A second round after a fix | The same item folder again with a short `report.md` ("Lần 2: viền đã sạch") and the new pictures only. |
| Waiting for the answer | No polling. With questions, Claude waits on `review_wait` (no polling) for up to 30 minutes and gets the answer by itself; after that, Helm copies the message and Hùng pastes it into that Claude session. |
| The answer coming back | Compact: `Review #id: Commit + build — "chưa build"`. |
| The skill itself | Loaded only in a chat where Review is on, and kept short (about 25 lines): when, the one call, the chat line. |

Rough numbers for a report like #1730/#1786: today ~900 output tokens in the chat. With Review: the same ~900 once in
`report.md` + ~5 in the chat; a second round ~100. Without these rules (report repeated in the chat, an HTML page
around it) it would be ~2,000–6,000.

## SDK additions (core release, SDK 1.3, add-only)

A package may not ship native code, has no folder of its own and cannot sync files today. Review needs:

1. **`IToolContext.Files`** → `IToolFiles { string LocalFolder }`: a device-local folder of the tool, not synced, on
   the fork in developer mode.
2. **`IToolWebHost`** (via `IToolShell`): an Avalonia control that shows web content from one folder, with the rules
   above; WebView2 on Windows (already shipped for SSH), Android's WebView on the phone.
3. **`IToolShell.OpenWindow(key, title, content)`** (PC): a window of Helm's (frame, theme, remembered size and
   place) showing a tool's control; the same key brings the open window to the front instead of a second one.
4. **`IToolShell.OpenTool(id, bringToFront: true)`**: open the tool's page and bring Helm in front (today's
   `OpenTool` only switches the page), plus a way to pass which item to select (an argument the page receives).
5. **`IToolData.Blobs`**: put / get / delete an encrypted file blob of the tool (the core's `BlobStore` that Vault
   uses), so a synced record can carry files. On the fork in developer mode.

## Developer mode first

- Built in `tools/Review/` (Core, UI view + entry, Windows part if any, Tests), against the SDK only, in General →
  Tools → Develop…: its data and folder are the fork's, never real data.
- Tried with a test Helm (`--no-elevate --allow-multiple --data-dir <scratch> --test-offscreen`, only Review on) and
  an MCP client on that data folder's pipe; then on Hùng's Helm in developer mode with a real Claude session.
- Gallery pages: Review · Report with pictures / Plan to approve / HTML page / Empty.
- Released as `tool/review/v0.1.0` only after Hùng uses it for real.

## Plan

| Phase | Content |
|---|---|
| **P0** | SDK 1.3 (the five additions), core release. **Built 2026-12-09** (docs/tool-packages.md, "SDK 1.3"); not released |
| **P1** | **Built 2026-12-09** (see below). Review 0.1 (PC): inbox watcher + import (front matter, link checks, move), store, 7-day sweep, answer file, `review_wait`/`review_list`, the tab (report, pictures, viewer, HTML, text files, answer bar, Lưu/Đóng, Mở thư mục), Gallery, tests, the `helm-review` skill (draft on Skill Hub) |
| **P1.5** | **Built 2026-12-10** (see below). Saved items sync between PCs (`review.saved` + blobs), files downloaded on open |
| **P2** | A comment on a picture or a spot in it (goes back to Claude with the answer); two pictures side by side (before/after); plan approval step by step (✓/✗/note per step); more kinds: GIF/video, diff, CSV as a table |
| **P3** | Phone: saved items readable on the phone; later, answering an open item from the phone (Claude continues on the PC) |

## Gallery demo (2026-12-09, `feat/review-tool`)

`tools/Review/`: Core (`ReviewItem`, `ReviewBook` with answers, history and the 7-day sweep, `ReviewMarkdown`: the
Markdown a report needs) and the view project (`ReviewView`, `ReviewViewModel`, `MarkdownView`, `PictureViewer`,
`ReviewDemo`). No entry point, store or MCP yet (P1). Gallery: Review · Report / Pictures / Picture viewer / Plan (HTML,
second round) / Saved / Close a temporary one / Empty. 8 tests (core + headless view).

- The HTML tab shows a card ("Mở trong trình duyệt") until SDK 1.3 brings the web view.
- The list on a phone is one column; the item opens over it with a back button.

## P1 as built (2026-12-09, `feat/review-tool`)

- **Entry** `ReviewTool` (id `review`, Planning, needs SDK 1.3), `tool.json`. `ReviewService` is the tool's background
  part: loads the items (`ReviewDisk`: `<storage>/items/<id>/item.json` + files), sweeps, watches the inbox
  (FileSystemWatcher + a scan every 30 s), imports off the UI thread, then shows the item where Hùng chose
  (`IToolNavigation.Show(id)` or `IToolWindows.Open("item-<id>")`). Settings (open in, text size, ask before closing)
  in the tool's settings store.
- **Import** (`ReviewInbox`): refuses a folder with any link (writes `.refused`, drops `.ready`) or over 50 files /
  200 MB; brings in pictures named by path (moved from Temp/tmp/McpShots/system temp, copied otherwise; a bare name is
  looked up beside the pictures already found); moves the folder into the item's own folder. What it could not do
  shows as a warning card above the report (`ReviewItem.Notes`), never inside Claude's text. The same inbox folder
  again is a new round of the same item.
- **Elevated Helm**: `ElevatedFileAccess` checks a named picture with the session's linked (non-elevated) token
  (`AccessCheck` on the file's security descriptor) before reading or deleting it.
- **Answer**: `<inbox>/<project>/<item>.answer.md` (LF), deleted when a new round comes or the item goes. MCP
  `review_wait(project, item, timeout_s ≤ 600)` and `review_list(project?)`, both read-only.
- **HTML tab**: the page in `IToolWebView` when the device has one, else the card with "Mở trong trình duyệt".
- **Developer mode** uses `~/.helm/review/inbox-dev` so a dev build never takes a real report.
- **Checked**: 24 tests (core, import with a real junction, rounds, answer file, restart, the service with
  `review_wait`); a test Helm (`--no-elevate --data-dir <scratch> --test-offscreen`, only Review on) installed the
  package, imported a folder dropped in the inbox (pictures moved out of a Temp\McpShots folder), opened the Review tab
  by itself, showed `plan.html` in WebView2 with a network picture blocked, and an answer given through UI Automation
  wrote the `.answer.md` file.
- **Answer to the session**: a session waiting on `review_wait` gets it by itself; otherwise sending copies the
  message to the clipboard with a notice (see "The answer back"); Hùng pastes it.
- **Questions sheet**: every question needs an answer; under them one optional "Ghi chú thêm" box (in the answer
  file, the message and `review_wait` as `note`); Enter sends, Shift+Enter is a new line.
- **List**: Shift picks a range, Ctrl one more; Lưu / Đóng act on all picked (temp items deleted after one question).
- **Not yet**: P1.5 sync of saved
  items; Android (not built on this PC); the elevated path was not run elevated (the test Helm ran with
  `--no-elevate`). UI Automation does not see controls drawn after a native web view while the HTML tab is shown.

## 0.1.2 (2026-12-10): files to open, not only pictures

Hùng: a reply that names files he must open in File Explorer ("tags.txt, todo.txt in the scratchpad") is a reason for
Review. The reader now brings in documents named by their **full path** (.txt .log .md .json .csv .tsv .xml .yaml
.diff .patch .html) as tabs, always **copied** (the agent may still use its own file; pictures from temporary folders
are still moved); in the text the path reads as the file's name; a fetched file never replaces report.md/questions.md
(it becomes `file-<name>`). The skill gains the trigger and a "files only" way: the message stays in the chat, its paths
replaced by names, and an item with only the files goes to Review.

A developer build reads both inboxes (Hùng, 2026-12-10): `inbox` (real sessions' reports, which the installed Review
would take but cannot while the developer build runs in its place) and `inbox-dev` (tests). Items keep the inbox they
came from (`ReviewItem.Inbox`), so each answer file goes back beside its own folder. Their items live in the developer
build's test data.

## P1.5 as built (2026-12-10, develop)

`ReviewSync` (tool project): a saved item is a record of `review.saved` (`SavedReview`: the item without device-local
fields, and its files as `SavedReviewFile(path, size, ToolBlob)`), LastWriterWins, deletions guarded,
`BlobReferences` = the files' blobs, so the record goes only after its files are uploaded and a blob no record names
is collected. Pushed when an item becomes saved or a saved item changes (answers, a new round); a file already
uploaded with the same path and size keeps its blob. Records from another device are put into the book (`Put`); their
files download the first time the item is opened (`ReviewViewModel.Opened`), into the item's folder only (a path that
leaves it is refused). A saved item deleted on one device leaves every device. Items saved before sync go out at start.
Temporary items never sync. Only where Helm has a blob store (`IToolBlobs` registered); a developer build syncs nothing
(its data is the fork).

Not yet: a way to delete a saved item (Đóng only closes it: needs a UI, Gallery first); "Đang tải…" while files of a
saved item from another device download (today the picture says it is missing until it arrives); the size question
over 50 MB on Lưu; tried between two real PCs (needs a release: developer mode never syncs).

