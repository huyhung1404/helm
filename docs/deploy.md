# Deploy: releasing Helm and tools from Helm (PC)

Decided with Hùng on 2026-12-10. Until now, each release meant logging into GitHub and pressing **Approve** in the
`release` environment. Deploy moves that button into Helm without removing the gate: Helm approves through GitHub's
API, and only after Hùng draws his **9-dot pattern** in Helm. **One pattern per batch ("lô")**: a batch is, for
example, Helm v0.111.0 + Flow 0.2.0 + Keyboard 0.1.4 made stable. Helm then approves each item when its run waits for
a reviewer. Helm's `release.yml` waits at its start; `tool-release.yml` waits after its build.

## Parts

| Part | Where | Phase |
|---|---|---|
| Pattern rules, sealed token, Actions client, batch session, workflow diff | `src/Helm.Core/Deploy/` | P0 ✅ |
| `PatternLock` (the 9-dot grid, drawn by itself, no automation peer) | `src/Helm.Ui/Ui/PatternLock.cs` | P0 ✅ |
| Injected-mouse guard (`IHandInputGuard`, Windows: LLMHF_INJECTED) | `Helm.Ui/Ui/HandInputGuard.cs`, `Helm.Ui.Windows/InjectedMouseGuard.cs` | P0 ✅ |
| Batch prompt, General → Releases | `src/Helm.Shell.UI/Deploy/`, `src/Helm.Shell.Windows/Deploy/` | P0 ✅ |
| SDK 1.4 `IReleaseGate` / `IReleaseBatch` (tool `deploy` only) | `src/Helm.Sdk/Releasing/`, `src/Helm.ToolHost/ToolReleaseGate.cs` | P0 ✅ |
| Deploy tool: batches, floating progress bar (move, shrink to a ring), checks before and after | `tools/Deploy/` | P1 ✅ (not yet run against GitHub) |
| Versions page: Helm releases, tools preview/stable, promote, yank (`tool-yank.yml`), log | `tools/Deploy/` | P2 |
| MCP: `deploy_status`, `deploy_versions`, `deploy_log`, `deploy_prepare` (never approves) | `tools/Deploy/` | P3 |

## The token

- A **fine-grained** personal access token (`github_pat_…`) for **only** the Helm repository, with these permissions:
  Actions read and write (read runs, cancel, start `tool-promote.yml`), Deployments read and write (approve the
  environment), Metadata read. **No Contents**: tags are still pushed with git, using Hùng's own git credentials.
  Expiry 90 days. Helm reads the expiry from GitHub and warns 7 days before it.
- Sealed twice in `settings/deploy/token.bin`: first AES-256-GCM under a key that Argon2id makes from the pattern
  (256 MiB, 3 passes, about 2 s), then DPAPI for this Windows user. Without the pattern nobody can read it, not even
  code that reads Helm's files as this user. It is never synced, logged, shown or given to a tool or to MCP.
- Wrong patterns: the 3rd makes you wait 30 s, the 4th 5 min, the 5th **wipes** the token (the file is overwritten,
  then deleted). A right pattern resets the count. The count is kept in the DPAPI layer: an attacker who restores an
  old copy of the file resets it. That attacker still has to guess offline at about 2 s per guess.
- A pattern needs at least 6 dots, each used once. The common shapes are refused in every rotation and mirror, read
  in both directions: the border, S, Z, U, C, Π, N, L, and the rows or columns in order. A straight stroke over an
  unused dot takes that dot too, as on Android (`UnlockPattern.Normalize`).

## A batch (`ReleaseSession`)

The prompt is drawn by Helm core, never by the tool that asks. It shows each item (title, tag, commit, workflow) and,
for every workflow that changed since Helm last approved it, the changed lines. The diff comes **before** the drawing,
because nothing is shown again afterwards. Once the pattern is right, the session holds the opened token in memory
and approves a run only when all of the following hold:

- the run's workflow is the item's (`release.yml`, `tool-release.yml`, `tool-promote.yml`);
- its commit is the item's commit (full SHA);
- a Helm or tool item: the run was started by a **push** of the item's tag. A promotion: a `workflow_dispatch` on
  main that this batch started itself;
- the run was started by the token's owner, and made after the batch opened (2 minutes of clock skew allowed);
- the workflow file at that commit, read from raw.githubusercontent.com, has the same hash as the text Hùng was shown
  (line ends are ignored);
- the run's environment is one this token may approve.

An item is bound to the first run approved for it. Any other run needs a new batch, and so does running one again (below).
Once every item is approved the batch has nothing left to approve, but it keeps the token to **read** the runs to their
end: without it GitHub allows 60 reads an hour for the whole PC, which ran out during a release (403, 2026-12-24). It
closes when the Deploy tool says the batch is over, when it is stopped, after **2 hours**, or when Helm quits; the token
is then dropped. The tool may read through the batch (`IReleaseBatch.ReadAsync`), only the paths a release needs
(`GitHubActionsClient.Readable`). Malware that reads Helm's memory during a batch could take the token. Such malware could already read
Hùng's git credentials, so the batch adds little to that risk.

Only one prompt can be open at a time. A stroke drawn while any injected mouse input was seen (SendInput, scripts,
UI Automation moving the pointer) is refused before it is tried, so it costs no try. Touch input reaches Avalonia
through WM_POINTER and is not checked this way.

### Running a failed part again (SDK 1.6)

"Chạy lại phần hỏng" in Deploy (or MCP `deploy_rerun`) opens a **new batch, with a new pattern**, whose items name the
runs of the last one (`ReleaseLine.RerunOf`). No commit, tag or push. The prompt says "· chạy lại" after each title. For
such an item the session:

- is bound to that run id from the start, and checks everything above except the run's age;
- checks the workflow file too before it runs anything (a job may run again without waiting for approval);
- runs the run's **failed jobs** again (`rerun-failed-jobs`; what passed is kept), once; a run that still waits for
  approval, such as a tool held for a Helm that failed, is not run again but simply approved in its turn;
- ignores the old attempt until GitHub shows the new one, and approves the run at most once.

Offered for runs that failed, were cancelled or were never approved; not for one that succeeded, nor for one Helm refused
to approve. Deploy keeps the last batch in memory only: after a restart of Helm, run it again on GitHub.

### Tests that fail now and then

`release.yml` and `tool-release.yml` run the tests through `scripts/test-retry.ps1`: a failed test runs once more by
itself. If it passes, the release goes on and the item says "Test chập chờn, chạy lại mới qua: …" (the log too); if it
fails again, the release stops and the item names it. Build errors, crashes, errors outside a test and more than 20
failures stop it at once. `ci.yml` has no second try: a flaky test stays red there, or nobody mends it. The messages are
annotations of the job, so Deploy reads them without the job's log.

## Developer mode

A Deploy tool running in developer mode (a build from source) gets the gate of the **test repository**, never the
real one (`ToolInstance`: `development ? Sandbox : Real`). Set it up in General → Releases → "Test repository": a
repository of Hùng's with an environment `release` that requires him as reviewer, plus its own token. It can never be
Helm's own repository.

## Setting it up (Hùng)

1. GitHub → Settings → Developer settings → Fine-grained tokens → Generate new token. Repository access: only
   huyhung1404/helm. Permissions: Actions **Read and write**, Deployments **Read and write**. Expiry: 90 days.
2. Helm → General → Releases: paste the token, draw a new pattern, then draw it again. Helm checks the token with
   GitHub before sealing it.
3. (For developing Deploy) create a test repository with a `release` environment that requires you as reviewer, a
   copy of the three workflows, and a token for that repository only. Then set it under "Test repository".

## Tests

`tests/Helm.Tests/Deploy/ReleaseGateTests.cs`: pattern rules, the token store (seal, wrong patterns, waits, wipe,
change of pattern) and the session against a fake GitHub (approves a matching run once; refuses another commit,
another person, another tag, another workflow, an old run or a changed workflow file; an item stays bound to its run;
the batch stays open to read after the last approval and closes after its lifetime; a re-run runs only the named, failed
run again, once; a promotion is approved only after the batch started it).
`tests/Helm.Ui.Tests/DeployViewTests.cs`: the grid (dots, a stroke over a free dot, no automation peer) and the prompt
(a wrong pattern, then the right one opens the batch; a short stroke is never tried; the changed workflow is shown).
Gallery: Deploy · Batch prompt / One item / General · token setup / General · token ready.

**Not yet tested against GitHub** (P0 has no caller until P1's Deploy tool): approving with a real token on the test
repository is the first P1 check.

## P1 as built (2026-12-10, `feat/deploy`)

`tools/Deploy` is a tool package (Windows, SDK 1.4). It needs no new Helm release.

- **Repository folder** (setting, default `C:\Project\Helm`). Before anything else it runs `git fetch --tags origin`,
  then reads with git: the branch, a clean tree, `origin/main` and `origin/develop`, the latest `v*` tag,
  CHANGELOG's `[Unreleased]` bullets, and for each `tools/*/tool.json` its last `tool/<id>/v*` tag and the commits in
  its folder since that tag (`RepoReader`).
- **Candidates** (`ReleasePlanner`):
  - Helm when `[Unreleased]` has bullets (next minor version);
  - each Windows tool with commits since its tag (next patch, or `tool.json`'s version when it is newer or was never
    released);
  - each tool whose preview in `tool-index.json` is newer than its stable version (a promotion).
- **Checks**: Repository (origin is the gate's repository), On main (and a clean tree), Up to date (HEAD =
  origin/main = origin/develop), CI green on HEAD (public API), Changelog, Token. A failed check blocks the batch,
  except CI still running or not found, which only warns.
- **A batch** (`BatchRunner`):
  1. Fetches and checks again.
  2. Makes **one** release commit with every change: `Directory.Build.props`, `[Unreleased]` → `[x.y.z] - date`, and
     each `tool.json` (version, plus `"channel": "stable"` when "Also stable" is ticked).
  3. Asks Helm for the pattern (`IReleaseGate.BeginAsync`, which shows the workflow file at that commit).
  4. Tags (annotated) and runs `git push origin HEAD:main HEAD:develop <tags>` with the user's git credentials. If the
     pattern is cancelled, the commit is undone (`reset --keep`).
  5. Starts promotions (`DispatchAsync`), then reads each run every 8 s through the batch and approves it when it
     waits. **A tool is held until Helm is published** when both are in the batch.
  6. Reads through the batch until every item is over; if the batch closed before (2 hours), without a token every 90 s.
     A tool whose Helm failed is let go ("Chưa duyệt vì Helm chưa ra"): its run stays waiting for a re-run of both.
  7. Checks the result: Helm's release is published with `Helm-win-Setup.exe` and `Helm-android.apk`, each with a
     SHA-256 digest; the tool index lists the version.
  8. Writes the log (`history.json`) and learns how long each step takes (`step-times.json`) to estimate the time
     left and to flag a step as Slow when it takes more than twice as long as usual.
- **MCP** (`DeployMcp`, 2026-12-14): `deploy_status` (read-only) lists the candidates, the checks and the running
  batch (`progress_only` for the batch alone, no git or GitHub reads); `deploy_start(items, stable?)` brings Deploy to
  the front and starts a batch of the named candidate keys ("helm", a tool id, "keyboard:stable"). Helm asks before
  the call (it changes something), and the batch still asks for the 9-dot pattern: nothing is committed, tagged or
  pushed without it, and a cancelled pattern returns `started=false`. `deploy_rerun` runs the failed part again, with the
  same question and pattern.
- **Overlay** (`OverlayHost`): an Avalonia window of the tool. It is topmost, not activated when shown, and not in the
  taskbar. It is placed at the bottom right the first time, then where it was left (and moved back if that monitor is
  gone). It moves by dragging or with the ⋯ menu (a corner), opens and collapses with a double click, and shows Close
  once the batch is over. It closes when the tool stops (`OverlayLifetime`).
- **Tests** (`tools/Deploy/Helm.Tools.Deploy.Tests`, 14): release files, the planner and its checks, progress (time
  left, Slow), reading this repository, and whole batches against a real git repository whose origin is a local bare
  repository, with GitHub and the gate faked:
  - commit, tags and push reach main and develop;
  - the tool is approved only after Helm is done;
  - every item ends Done, with a log entry and a notification;
  - cancelling the pattern leaves the repository as it was;
  - a stale main is refused before anything changes.
- **Not yet done**: a run against GitHub (the test repository first), and MCP (P3).
