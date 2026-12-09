---
name: helm-review
description: Send a result to Helm's Review tab instead of the chat (bật review, gửi lên Review). Only in a chat where the user turned it on.
---

# Helm Review

Draft, kept beside Review's reader (docs/review-tool.md): when Helm learns to read something new, this file changes in
the same commit and is pushed to Skill Hub with that release.

## When

Off by default. On after the user says "bật review" (or "gửi lên Review") in this chat, until "tắt review".
While on: every result with pictures, an HTML page, a long report, a plan to approve or a question goes to Review.

## How

1. Write `%USERPROFILE%/.helm/review/inbox/<project>/<yyyy-MM-dd-HHmm>-<slug>/report.md`
   (`<project>` = the repo folder's name):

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

   Pictures: just write their paths in the sentence that talks about them. No markup, no copying, no moving: Helm
   fetches them and draws them. Other files (a log, an existing .html) can be saved in the same folder.
2. Write an empty `.ready` file in that folder, last.
3. Say in the chat exactly: `Đã đẩy lên Review.` Nothing else.
4. End the turn. The answer comes back as a message in this session: Helm copies it when the user sends and the user
   pastes it here (`Review "<title>" (<project>/<slug>) — Anh đã trả lời:` then one `- <question>: <reply>` line each).
   Or read `<slug>.answer.md` beside the folder.

Developer mode (a dev build of Review): the same, in `%USERPROFILE%/.helm/review/inbox-dev/`.

Waiting is optional: `review_wait(project, item)` returns the answer as soon as it is sent (MCP, read-only).

Second round after a fix: the same folder name again, a short report ("Lần 2: …") and the new picture paths.

Never write HTML or styling for a report: how it looks is Helm's job.
