---
name: helm-review
description: Shows Claude's results in Helm's Review tab instead of the chat. Use when a result has pictures, an HTML page, a long report, a plan to approve or a question for the user to decide. Triggers: "gửi lên Review", "xem trên Helm", "duyệt plan", "send to Review". Not for short plain answers.
---

# Helm Review

Source: `tools/Review/SKILL.md` in the Helm repo (changes with Review's reader, pushed here with each Review release).

## When

On by itself, in every chat, when Helm's Review is installed on this PC (the folder `%USERPROFILE%/.helm/review/`
exists; missing → report in the chat as usual).
Goes to Review: a result with pictures, an HTML page, a long report, a plan to approve, a question the user must decide.
Stays in the chat: short answers, plain progress notes, anything with no picture and nothing to decide.
The user says "đừng gửi Review" / "tắt review" → the chat for the rest of this session, until "gửi lên Review".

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
   fetches them and draws them. Other files (a log, an existing .html) can be saved in the same folder.
2. Write an empty `.ready` file in that folder, last.
3. Say in the chat exactly: `Đã đẩy lên Review.` Nothing else.
4. No `questions.md` → end the turn.
   With questions → wait for the answer: call Helm's MCP `review_wait(project, item = <folder>, timeout_s = 600)` again
   each time it says nothing yet, 30 minutes in all. The answer arrives → go on with it in the same turn.
   30 minutes pass, or the tool is missing or fails → end the turn: Helm then copies the answer when the user sends,
   and the user pastes it here (`Review "<title>" (<project>/<folder>) — Anh đã trả lời:` then one
   `- <question>: <reply>` line each). Or read `<folder>.answer.md` beside the folder.

Second round after a fix: the same folder name again (same tail), a short report ("Lần 2: …") and the new picture paths.

Never write HTML or styling for a report: how it looks is Helm's job.
