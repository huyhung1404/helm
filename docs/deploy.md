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
| Deploy tool: batches, floating progress bar (move, shrink to a ring), checks before and after | `tools/Deploy/` | P1 |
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

An item is bound to the first run approved for it. Any other run, a re-run included, needs a new batch. The batch
closes when every item is approved, when it is stopped, after **2 hours**, or when Helm quits; the token is then
dropped. Malware that reads Helm's memory during a batch could take the token. Such malware could already read
Hùng's git credentials, so the batch adds little to that risk.

Only one prompt can be open at a time. A stroke drawn while any injected mouse input was seen (SendInput, scripts,
UI Automation moving the pointer) is refused before it is tried, so it costs no try. Touch input reaches Avalonia
through WM_POINTER and is not checked this way.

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
the batch closes after its lifetime; a promotion is approved only after the batch started it).
`tests/Helm.Ui.Tests/DeployViewTests.cs`: the grid (dots, a stroke over a free dot, no automation peer) and the prompt
(a wrong pattern, then the right one opens the batch; a short stroke is never tried; the changed workflow is shown).
Gallery: Deploy · Batch prompt / One item / General · token setup / General · token ready.

**Not yet tested against GitHub** (P0 has no caller until P1's Deploy tool): approving with a real token on the test
repository is the first P1 check.
