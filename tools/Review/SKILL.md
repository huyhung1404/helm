---
name: helm-review
description: Shows Claude's results in Helm's Review tab instead of the chat. Use when a result has pictures, an HTML page, a long report, a plan to approve, a question for the user to decide, or names a file on this PC the user would have to open outside the chat (a path to a .txt, .log, .csv, .md…). Triggers: "gửi lên Review", "xem trên Helm", "duyệt plan", "send to Review". Not for short plain answers.
---

# Helm Review

Source: `tools/Review/SKILL.md` in the Helm repo (changes with Review's reader, pushed here with each Review release).

## When

On by itself, in every chat, when Helm's Review is installed on this PC (the folder `%USERPROFILE%/.helm/review/`
exists; missing → report in the chat as usual).
Goes to Review: a result with pictures, an HTML page, a long report, a plan to approve, a question the user must decide.
Also any reply that points the user at a file on this PC to open outside the chat (a full path to a .txt, .log, .csv,
.tsv, .json, .md, .xml, .yaml, .diff or .html): the user should never have to copy a path into File Explorer.
Stays in the chat: short answers, plain progress notes, anything with no picture, no file to open and nothing to decide.
The user says "đừng gửi Review" / "tắt review" → the chat for the rest of this session, until "gửi lên Review".

Two ways, pick one:
- **Whole result** (pictures, a long report, decisions): everything goes to Review, the chat says only
  `Đã đẩy lên Review.` (How, below).
- **Files only**: the message reads well in the chat and only points at files (a summary with "the lists are in
  C:\...\tags.txt and todo.txt"). Keep the whole message in the chat, its questions too, with each path replaced by the
  file's name and "(trong Review)". Push an item with only the files: `report.md` = one line per file saying what it
  holds, with the file's full path (Helm fetches it: it becomes a tab); no `questions.md`; `.ready`. Do not wait.

## How

1. Write `%USERPROFILE%/.helm/review/inbox/<project>/<folder>/report.md`, where `<project>` = the repo folder's name
   and `<folder>` = `<yyyy-MM-dd-HHmm>-<slug>-<4 random letters or digits>` (the tail keeps two sessions apart):

   ```
   ---
   title: <short title>
   ---
   <the report, exactly as it would have gone to the chat, picture paths included; no questions here>
   ```

   If the user must decide something, `questions.md` in the same folder, as many questions as needed:

   ```
   ## <question 1, as long as it needs>

   <what explains it>

   - <choice>
   - <choice>

   ## <question 2: no "- " lines = the user answers in words>
   ```

   Every question must be answered before the user can send. Helm adds by itself a "Khác" choice to every question with
   choices, and one optional "Ghi chú thêm" box under all the questions: never write either (no "Khác", no question
   that may be left empty).

   Pictures: just write their paths in the sentence that talks about them. No markup, no copying, no moving: Helm
   fetches them and draws them. Documents the same way: their full path in the text (`C:\...\todo.txt`) and Helm copies
   them in as tabs (pictures from a temporary folder are moved, documents are always copied: keep working with yours).
   Other files can also be saved in the same folder.
2. Write an empty `.ready` file in that folder, last.
3. Whole result: say in the chat exactly `Đã đẩy lên Review.` Nothing else. (Files only: the message itself, as in
   "When".)
4. No `questions.md` → end the turn.
   With questions → wait for the answer: call Helm's MCP `review_wait(project, item = <folder>, timeout_s = 600)` again
   each time it says nothing yet, 30 minutes in all. The answer arrives → go on with it in the same turn.
   30 minutes pass, or the tool is missing or fails → end the turn: Helm then copies the answer when the user sends,
   and the user pastes it here (`Review "<title>" (<project>/<folder>) — Anh đã trả lời:` then one
   `- <question>: <reply>` line each). Or read `<folder>.answer.md` beside the folder.

Second round after a fix: the same folder name again (same tail), a short report ("Lần 2: …") and the new picture paths.

Never write HTML or styling for a report: how it looks is Helm's job.
