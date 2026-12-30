# Tool packages

Status: **approved** 2026-12-08 (Hùng took the recommended answer to all four questions, §8). P0 in progress on
`feat/tool-packages`. Spikes on `spike/tool-packages`: Android load (`50854d5`), PC reload
(`1b0aea1`). Nothing here is built yet.

## Why

Helm ships as one app: a change to one tool means building, testing and releasing all of Helm, then waiting for the
updater on every device. Tools that change often (Flow first) should update on their own, in seconds, on PC and
Android, and be developed live inside the Helm in daily use.

## What changes

| Today | With tool packages |
|---|---|
| Every tool is compiled into Helm | Helm = **core** (shell, sync, MCP, platform pieces, `Helm.Sdk`) + **tools loaded at run time** |
| A tool change = a Helm release | A tool change = a **tool release**: CI builds, tests and signs that tool only |
| Developing a tool = Gallery or a test Helm | **Dev mode** in the main Helm: one tool runs from the local source, reloads on save, on a **fork of its data** |

Built-in tools stay built in until someone moves them (one at a time, when touched). New tools are packages from day
one. The core is released only when `Helm.Sdk` gains something, or for the core's own work.

## Spike results (the facts this design rests on)

- **Android** (LDPlayer, Release build): a tool DLL Helm was not built with loads into its own `AssemblyLoadContext`,
  shows in the menu, opens its page, and shares Avalonia, Helm.Core and DI with Helm. Rebuilding the tool took ~3 s
  and needed no Helm rebuild.
- **Trimming is the catch on Android**: a Release build strips what Helm itself does not use (Avalonia lost
  `Expander`; .NET lost `BigInteger.Pow`, a `Regex` overload, `PriorityQueue`; `System.Formats.Tar` was not in the
  APK). Rooting the shared assemblies fixes it: APK x64 71.6 → 73.8 MB (Helm's shared libraries) → 76.9 MB (+ the
  main .NET libraries). Turning trimming off is not allowed with AOT. Size is accepted (Hùng, 2026-12-08).
- **PC**: a tool loaded from bytes into a collectible context reloads in place while Helm runs: **73–79 ms**, tool
  build ~2 s, the tab keeps its place. Old contexts were never collected but cost ~0.1 MB per reload.
- Expected, not yet measured: on Android a package's code is JIT-compiled (Helm's own code is AOT), so a tool's first
  page open is slower than a built-in tool's; later opens are the same.

## 1. `Helm.Sdk`: what a tool may use

A tool references **only** the SDK set. Anything else it ships inside its package (private, managed-only).

| In the SDK set | Notes |
|---|---|
| `Helm.Sdk` (new) | The contract: tool entry point, data, settings, MCP, notifications, navigation, hotkeys (PC), clipboard, dispatcher |
| `Helm.Ui` | `HelmTheme`, shared controls, `PageFrame` |
| Avalonia (Base, Controls, Markup, Markup.Xaml, Themes.Fluent) | **Pinned version**: an Avalonia upgrade that breaks tools is an SDK major bump |
| CommunityToolkit.Mvvm, FluentIcons | |
| Microsoft.Extensions.DependencyInjection.Abstractions, Logging.Abstractions | |
| .NET: CoreLib, Runtime, Collections, Linq, Runtime.Numerics, Text.RegularExpressions, IO.Compression, Formats.Tar, Text.Json, Net.Http | Grows on request (a core release) |

Not in the set: `Helm.Core`, `Helm.Core.Windows`, `Helm.Shell*`, module projects. Today's tools use those directly;
`Helm.Sdk` wraps the parts a tool needs, so the core can change without breaking packages.

The Android app roots the whole SDK set (`TrimmerRootAssembly RootMode="All"`, as in the spike's
`HelmToolPackages`/`HelmToolPackagesBcl` switches, made permanent).

### Entry point

```csharp
// Helm.Sdk
public interface IHelmTool
{
    ToolInfo Info { get; }                        // id, name, description, group, icon (vector), platforms
    void ConfigureServices(IServiceCollection services, IToolContext context);
}

public interface IToolContext
{
    IToolData Data { get; }                       // synced collections, logs and settings of this tool only
    IToolSettings Settings { get; }               // device-local settings
    IToolMcp Mcp { get; }                         // register the tool's MCP tools
    IToolShell Shell { get; }                     // open a page, show a notification, clipboard, dispatcher
    IToolHotkeys? Hotkeys { get; }                // PC only, null on Android
    bool IsDevelopment { get; }                   // dev mode: data is the fork
}
```

The tool also registers its page (`services.AddToolPage<FlowView>()`) and, per platform, an optional platform piece
(the Android widget, a Windows-only window), in the platform part of the package.

**Each tool gets its own DI container**, built from what it registers plus the `IToolContext` services. Helm never
puts tool types into its own container, so a tool can be unloaded and loaded again (dev mode, PC updates).

### Data through the SDK

`context.Data.Collection<T>(options)` replaces `services.AddSyncedCollection<T>`. The SDK enforces the tool's prefix
(`flow.`) and adds the tool to General → Sync's list (`SyncGroup`). In dev mode the same call returns a collection on
the **fork** (§4); the tool cannot tell, and does not need to.

### Versioning: add-only

- `Helm.Sdk` has a version `major.minor`. A package declares the minimum it needs (`"sdk": "1.3"`).
- Within a major, the SDK only **adds** (types, members, overloads). CI checks this against the last released SDK
  (`Microsoft.DotNet.ApiCompat`), and fails a core build that removes or changes something.
- A Helm whose SDK is older than a package asks for: keeps the tool's current version and says "Cần cập nhật Helm".
- A new major (rare: Avalonia major, a redesign) keeps loading tools built for the previous major for at least one
  release, or rebuilds them in the same PR.

## 2. Packages

A package is a zip per tool, version and platform:

```
flow-0.3.0-windows.zip / flow-0.3.0-android.zip
  manifest.json
  lib/Helm.Tools.Flow.Core.dll        portable (same file on both platforms)
  lib/Helm.Tools.Flow.UI.dll          portable
  lib/Helm.Tools.Flow.Windows.dll     the platform part (or .Android)
  lib/<private dependency>.dll
  signature                            ECDSA P-256 / SHA-256 over manifest.json
```

```json
{
  "id": "flow", "version": "0.3.0", "channel": "stable",
  "sdk": "1.0", "platform": "windows",
  "entry": "Helm.Tools.Flow.Windows.dll",
  "commit": "1b0aea1…", "builtAt": "2026-12-20T10:00:00Z",
  "files": { "lib/Helm.Tools.Flow.Core.dll": "sha256:…", "…": "…" }
}
```

On disk: `<data>/tool-packages/<id>/<version>/…` plus `current` (the version in use). The last **3** versions stay
for rollback.

### Signing

- One **tool signing key** (ECDSA P-256: built into .NET on Windows and Android, no extra library). Its public key is compiled into Helm (pinned, like the Android release cert).
- The private key is a secret of the GitHub `release` environment, so it signs only in a run Hùng approved (the same
  gate as Helm releases, see [release lockdown](development.md#who-can-release)).
- Helm verifies the signature and every file hash **when it installs** a package, and the hashes again **before each
  load** (cheap: a few small files). A failure: the package is not loaded, the previous version is used, the tool
  page says why.
- Only dev mode (§4) runs unsigned code, on PC, from a folder Hùng picked, with the DEV band visible.

### Loading

- Each tool loads into its own `AssemblyLoadContext`: what Helm carries (the SDK set) resolves to Helm's copy,
  anything else from the package's `lib/`.
- A tool that fails to load or throws while opening never takes Helm down: its page shows the error (Release builds
  on Android have no readable log) with **Dùng bản trước**.
- Helm counts failed opens; two in a row on a new version → back to the previous version automatically, with a
  notice.

### Updates

- CI keeps one signed **index** (`tool-index.json` on the branch `tool-packages`, see "P2 as built"): the latest version of each tool
  per channel and platform, with the package URL and hash. Helm reads it at start and every 6 hours (one request),
  as the Helm updater does.
- Channels per device, reusing Helm's update channel setting: **Preview** (PC by default) gets every approved tool
  release; **Stable** gets a version once it is promoted (a button in the tool's settings sheet on any device, or a
  workflow input).
- Applying: **Android** at the next app start (Mono cannot reliably unload). **PC** at once when the tool's tab is
  closed, otherwise a "Bản mới — mở lại tool" chip on the tab, which swaps it in place (the dev-mode reload).
- General → **Tools**: every package tool with its version, channel, "Dùng bản trước", and its last error.

## 3. Repository and CI

- Package tools live in the Helm repo: `tools/<Name>/` with `<Name>.Core`, `<Name>.UI`, `<Name>.Windows`,
  `<Name>.Android`, `<Name>.Tests`. The rules of CLAUDE.md hold (portable Core/UI, thin platform parts, one adaptive
  view); a tool's projects reference the SDK set only (enforced by `tools/Directory.Build.targets`).
- `Helm.Gallery` shows package tools too (the real view + fake data), unchanged.
- **Tool release** = a tag `tool/<id>/v<version>` (not `v*`, so Helm's release ruleset does not apply). Workflow
  `tool-release.yml`:
  1. build the tool for Windows and Android (no Helm build);
  2. run the tool's tests and the **SDK check** (its assemblies reference only the SDK set, at a version ≤ the declared
     one);
  3. package, hash, sign (in the `release` environment: waits for Hùng's approval);
  4. upload the zips to the tag's release and update `tool-index.json`.
- PC packages are built ReadyToRun (less JIT on first open). Android packages are JIT for now; measure, and look at
  AOT for packages only if first opens are slow.

## 4. Dev mode (PC)

Turned on per tool, in the main Helm: General → Tools → the tool → **Chế độ phát triển** → pick the tool's folder
(`tools/Flow`). Confirmation required; only on PC.

### Live reload

- Helm watches the tool's source folder (`*.cs`, `*.axaml`, `*.csproj`). After a quiet 0.8 s it runs
  `dotnet build tools/<Name>/<Name>.Windows -c Debug` in the background (the machine needs the .NET SDK; Helm says so
  if it is missing).
- Build OK → the tool reloads in place (spike: ~75 ms): new collectible load context, its DI container rebuilt, its
  MCP tools re-registered (agents get `tools/list_changed`), the tab keeps its place and reopens the same page.
- Build failed or the new version throws while opening → the running version stays; the DEV band turns red with the
  first error, click for all.
- The **DEV band** on the tool's page: version number, last reload (time, ms), data fork state, buttons **Phát hành**,
  **Làm mới dữ liệu thử**, **Tắt chế độ phát triển**.
- Later, if useful: `.axaml`-only changes applied without a build (Avalonia's runtime XAML loader).

### Data fork (Hùng, 2026-12-08: a dev build never touches real data)

- Turning dev mode on **copies** the tool's synced records (its prefix, e.g. `flow.*`), its synced settings and its
  device settings into `<data>/dev/<id>/` (its own encrypted replica file, same format as the sync replica).
- In dev mode `context.Data` and `context.Settings` read and write **the fork only**; the fork is **never synced**.
  The real records keep syncing between the other devices and this one untouched.
- The tool's MCP tools in dev mode work on the fork too (an agent testing Flow cannot damage real flows).
- **Làm mới dữ liệu thử** copies the real data again (asks first: the fork's changes are lost). Leaving dev mode keeps
  the fork 7 days, then deletes it.
- A schema change made in dev mode is tried on the fork. At release, real records go through the collection's
  `Migrate` (today's mechanism), and other devices on the old version keep working because newer records are
  invisible to them and never overwritten (`SchemaVersion`).

### Release from dev mode

**Phát hành** (or asking Claude to release):

1. checks: the tool builds in Release, its tests pass, the SDK check passes, its folder has no uncommitted change;
2. bumps the version (patch by default, editable), commits `release(<id>): v<version>`, tags `tool/<id>/v<version>`,
   pushes the tag and the commit (the button is Hùng's own action; Claude asks first, as for every push);
3. the band shows "Đang phát hành v0.3.1 · chờ duyệt" until CI publishes (approval in Actions);
4. when the index lists that version **built from the same commit**, Helm installs it, verifies it, leaves dev mode
   for that tool, and keeps the fork 7 days. CI failed → stays in dev mode, the band shows the failed step.

## 5. Android

- Package tools load at start from `<data>/tool-packages`; updates apply at the next start (§2).
- No dev mode on the phone. To try a dev build on a phone or LDPlayer: `scripts/push-tool.cmd <Name> android` builds
  the Android package with a **dev signing key**, which only Debug builds of Helm accept.
- Widgets, notification listeners and other manifest-declared Android components cannot come from a package (the
  manifest is fixed at APK build). A tool that needs one keeps that piece in the core (a thin, generic host the SDK
  exposes, e.g. "a home-screen widget showing a tool's card"), added in a core release.

## 6. Performance (Hùng, 2026-12-08: today's Avalonia tools feel slow on phone and PC)

Not caused by packages (load is milliseconds; only Android first opens pay JIT). The likely causes are in how pages are
written: 376 `ItemsControl` with no virtualization and 55 `BoxShadow` in the current views. Flow is built
performance-first as the proof (virtualized or self-drawn waterfall, no per-row shadows), measured on LDPlayer and PC
(page open time, frame time while scrolling 1,000 nodes) before the other tools are fixed.

## 7. Plan

| Step | What | Ships as |
|---|---|---|
| P0 | `Helm.Sdk` v1.0 (entry point, data, settings, MCP, shell); loader with signature and hash checks; package store and rollback; Android roots; General → Tools page; fix `--test-offscreen` (the window still appeared at 0,100) | **one Helm release** |
| P1 | Dev mode on PC: watch + build + reload, data fork, DEV band, release button | Helm release (core) |
| P2 | `tool-release.yml`, signing key, `tool-index.json`, channels, update check, auto rollback | CI + core release |
| P3 | Flow as the first package tool (its own design: waterfall, "Hiện tại", MCP) | tool releases only |
| P4 | Move built-in tools to packages when they are next touched (each a choice, not a project) | tool releases |

## 8. Decided (Hùng, 2026-12-08)

1. **Signing key**: a secret of the GitHub `release` environment; it signs only in runs Hùng approved.
2. **Where tools live**: `tools/<Name>/` in the Helm repo (one repo, one CI, the shared Gallery).
3. **Dev mode builds**: Helm runs `dotnet build` on save (true live reload).
4. **First open on Android**: JIT for now; measure, and look at AOT for packages only if it is slow.

## P0 as built (2026-12-08, `feat/tool-packages`)

- `src/Helm.Sdk` v1.0: `IHelmTool`, `ToolInfo`, `IToolContext` (data, settings, MCP, shell), `AddToolPage<T>`.
  `IToolShell` is smaller than §1 said: notify, post to the UI thread, open a tool (the clipboard is Avalonia's).
  A page view needs a public constructor without parameters as well (Avalonia's XAML loader; a Release build fails
  with AVLN3001 otherwise); Helm builds the page through DI with the constructor that takes the most services.
- `src/Helm.ToolHost`: manifest, ECDSA signatures, `ToolPackageStore` (inbox, verify, keep 3, rollback), loader,
  `ToolPages` (start, open, record failures, the problem page), `ToolPackagesView` (General → Tools → Tool packages).
- `src/Helm.ToolPack` (`helm-toolpack keygen | pack`), `samples/Helm.Tools.Hello`, keys: release in
  `%USERPROFILE%\.helm\tool-signing` (not in git; goes to CI in P2), dev in `scripts/tool-signing` (Debug builds only).
- Windows: `Helm.App/Hosting/PackagedTools.cs`. Android: `Helm.App.Android/Hosting/PackagedTools.cs` +
  `IPageFactory`, the SDK set rooted in the csproj.
- Not yet: updates from CI (P2), a package's first open timed on Android.

## P1 as built (2026-12-08, `feat/tool-packages`)

- **Turning it on**: General → Tools → Tool packages → a tool's **Develop…** (or **Develop a new tool…**) → pick the
  source folder → confirm. Helm finds the project (the only .csproj at the top, else `<Name>.Windows/*.csproj`), builds
  it, copies the tool's data, and runs the build in place of the package at once. A new tool joins the menu at Helm's
  next start (the menu is built once). PC only; Android has no developer mode.
- **Live reload** (`ToolDeveloper`, `ToolBuilder`): a change to `.cs`, `.axaml`, `.csproj`, `.props` or `.targets`
  (not under bin/obj) and 0.8 s of quiet → `dotnet build -c Debug -o <data>/dev/<id>/build`; it works → copied to
  `<data>/dev/<id>/bin` (what the next start loads) and swapped in on the UI thread (`ToolPages.SwapIn`: start, open
  one page as the check, then `ToolSlot.Replace`; that page is the one the tab shows). A build whose entry assembly is
  byte for byte the running one (builds are deterministic) is not reloaded. Fails → the running version stays, the
  band turns red with the first error, "All errors" shows the rest. Measured with Hello: build 2.0–2.4 s, load 7–30 ms.
- **A tool's place** is a `ToolSlot` (menu module, MCP provider, page host follow `Current`); on PC packages load into
  collectible contexts so they can be swapped too.
- **Test data** (`SyncFork`, `ToolForks`): `<data>/dev/<id>/replica.db` with its own DPAPI-protected key, the same
  format as the sync replica, filled from the real replica's live records of the tool's prefix (as stored, no
  migration) plus a copy of the tool's settings folder. Its engine has no transport: nothing syncs. The tool's MCP
  tools in developer mode are the build's, on the same test data. **Reset test data** (two clicks) copies the real data
  again and reloads. Turning off goes back to the newest working package and keeps the test data 7 days
  (`<data>/dev/tools.json`), deleted at a start after that.
- **The DEV band** above the page: build time, load time, when the test data was copied; Rebuild, Reset test data,
  Turn off developer mode.
- Moved to P2 (it needs CI): **Release** from the band (done in P2).
- Not done: `.axaml` changes without a build; MCP `tools/list_changed` (Helm's server says `listChanged: false`, so an
  agent sees a build's new tools at its next `tools/list`). An unloaded build may stay in memory while Avalonia still
  holds its types (small; gone at Helm's next start).
- Hand-tested on a test Helm (Hello in developer mode from a copy of its source): a failed build (red band, package
  still running), fixing the project → reload, a live `.axaml` edit → reload with the data kept, Press in developer
  mode leaves the real count alone, Reset test data, Turn off → the package with the real data. Not hand-tested: the
  folder picker (a system dialog would show on the real desktop), the MCP tools in developer mode.

## P2 as built (2026-12-08, `feat/tool-packages`)

- **A tool's tool.json** (next to its projects): `{ "id", "version", "windows": "<project>", "android": "<project>",
  "tests": "<project>" }` (android and tests optional; paths relative to the file). CI finds the tool of a tag by its id
  under `tools/*/` and `samples/*/`, and the tag's version must equal tool.json's.
- **`.github/workflows/tool-release.yml`** on a tag `tool/<id>/v<x.y.z>` (or by hand with the tag): job *build*
  (Windows runner) builds the Windows and Android projects in Release, runs the tests, runs the SDK check
  (`helm-toolpack check`: the tool's own assemblies may use only Helm.Sdk and Helm.Ui of Helm's); job *publish* (the
  `release` environment: approval + `HELM_TOOL_SIGNING_KEY`) packs and signs both platforms, uploads
  `<id>-<version>-<platform>.zip` to the branch **`tool-packages`** and lists them in its `tool-index.json` (+ `.sig`)
  as the **preview** version. `tool-promote.yml` (by hand: id, version) makes a preview version stable. `ci.yml`
  ignores `tool/**` and `tools` tags. Each tag has its own queue; tools released together write the
  index in turn (a refused push starts again from the newest index).
- **The branch `tool-packages`** (orphan, written only by CI as github-actions[bot]) holds `packages/<id>-<version>-<platform>.zip`,
  `tool-index.json` and `tool-index.json.sig`; Helm reads it through `raw.githubusercontent.com` (no API, no rate
  limit; the CDN may lag a few minutes). Not a GitHub release: the repository has **immutable releases** (a published
  release takes no new assets, which broke the first design, a fixed release `tools`, on its first run), and Helm's
  own updater reads the latest release. `ci.yml` does not run on that branch.
- **`tool-index.json`** (`ToolIndex`): tool → platform → `preview`/`stable` → version, url, sha256 of the zip, sdk,
  commit, builtAt; signed with the release key (`<index>.sig`). Helm refuses an index that does not verify or is older
  than one it saw (`tool-packages/index-seen.txt`).
- **Updates in Helm** (`ToolUpdater`, both platforms): 30 s after start, then every 6 hours, reads
  `https://raw.githubusercontent.com/huyhung1404/helm/tool-packages/tool-index.json` (no API: no rate limit;
  `HELM_TOOL_INDEX` = another URL or a local file, for test rigs). The channel is Helm's own update channel: Stable
  installs stable versions, Preview the newer of preview and stable. Installs what is newer than every installed
  version, not set aside here, and needs no newer SDK (else a note "needs a newer Helm"); also new tools (they join
  the menu at the next start). The zip must match the index's hash; the store then checks the package's signature and
  hashes as for any package. **PC**: a tool with no open page switches at once; an open page shows "<Tool> x is ready ·
  Reload". **Android**: from the next start. A tool in developer mode keeps its build. General → Tools shows when it
  last checked, **Check now**, and each tool's note.
- **Release from the DEV band** (`ToolReleaser`): Release… → version (next patch of tool.json) → checks (tool.json and
  its id, the folder has no uncommitted change, the tag is new), a Release build + SDK check + tests, then sets the
  version in tool.json, `git commit -- tool.json` ("release(<id>): v<x>"), `git tag -a tool/<id>/v<x>`,
  `git push origin <tag>` (only the tag; the commit goes with it). Then every 2 minutes: the run of tool-release.yml
  for the tag (public API: waiting for approval / building / failed with its link) and the index; when the index lists
  the version **built from that commit**, Helm installs it, turns developer mode off and the band's work is done. State
  in `<data>/dev/<id>/release.json`, resumed after a restart; gives up after 2 days.
- Hand-tested on a test Helm: the CI steps run locally with the dev key (find the tool, build, SDK check, pack, index,
  promote; a tool using Helm.Core fails the check), Preview update → "Reload" band → 0.3.0 with the data kept, a release
  without tool.json refused, a full release into a local git origin (commit + tag pushed), the "CI" done by hand →
  installed 0.3.1 and developer mode off. **Not run yet: the workflows on GitHub** (they need the setup below), Android
  installing an update.

### Setting up CI (once, by Hùng)

1. GitHub → Settings → Environments → `release` → **Secrets** → add `HELM_TOOL_SIGNING_KEY` = the whole content of
   `%USERPROFILE%\.helm\tool-signing\private.pem` (from `-----BEGIN` to `-----END …-----`).
2. Same environment → **Deployment branches and tags** → add the tag pattern `tool/*/v*` and the branch `main` (Tool
   promote runs from main). Keep `v*` and the required reviewer.
3. First real run: tag the sample, `git tag tool/hello/v0.1.0 && git push origin tool/hello/v0.1.0`, approve the run.
   The branch `tool-packages` appears with `packages/hello-0.1.0-*.zip` and `tool-index.json`. Devices on Preview
   install Hello; Stable devices only after Tool promote. (Helm 0.104.0 still looked for a release `tools`: tool
   updates work from 0.105.0.)

### Trying a package by hand

```powershell
dotnet build samples/Helm.Tools.Hello
dotnet src/Helm.ToolPack/bin/Debug/net8.0/helm-toolpack.dll pack --dir samples/Helm.Tools.Hello/bin/Debug/net8.0 `
  --entry Helm.Tools.Hello.dll --platform windows --version 0.1.0 --key scripts/tool-signing/private.pem `
  --out <data>/tool-packages/inbox/hello.zip
```

A Debug Helm on that data folder installs it at its next start. Android: `--platform android`, then
`adb push hello.zip /sdcard/Android/data/<package>/files/tool-packages/inbox/` (a Release APK accepts only the release
key).

## P3 as built (2026-12-08, `feat/flow`): Flow

Flow lives in `tools/Flow/` (Core, the entry + view project `Helm.Tools.Flow`, Tests; `tool.json` id `flow`). Decided
by Hùng: one flow = one problem (project tags to filter); Hùng and Claude write it equally (hand editing and MCP from
the first version); a node belongs to one flow (other flows are links); work for iKame goes in it too (E2EE).

- **Data**: an append-only event log in the synced collection `flow.events` (`RemoteWins`, `Urgent`): flows, nodes,
  branches and their states are rebuilt from it (`FlowBook`), so concurrent writers never conflict and nothing is
  lost. Creations are applied first, so an event from a device whose clock ran behind still finds its branch;
  unknown events are skipped.
- **Shape**: `FlowLayout` puts each node on a row and each branch on a lane (main = lane 0, other lanes reused once a
  branch ends), with fork, merge and reopen edges; hidden nodes (skeleton, filters) are joined to their nearest shown
  ancestor. `FlowViews`: skeleton, filters (decisions, dropped, open), accent-blind search, the way to a node.
  `FlowNow`: live branches with their next step, open questions and left-off thoughts, what others wrote since this
  device last looked, latest decisions.
- **Page**: Now beside the waterfall on a PC (tabs on a phone). The waterfall is one drawn control
  (`WaterfallCanvas`) in a ScrollViewer that draws only the rows in view, with text layouts cached per node.
  Headless, 1,000 nodes open in ~0.6 s and scroll at a median ~28 ms per full-window CPU frame; the page has under 40
  visuals in the waterfall whatever the flow's size. A node opens in a sheet: resolve, branch from here, next step,
  merge, reopen (a new branch pointing back, never editing the dropped one), show the way here, edit, drop (reason
  required).
- **MCP**: `flow_list`, `flow_get` (views now / skeleton / full / branch / path: never the whole graph by default),
  `flow_create`, `flow_add`, `flow_branch`, `flow_merge`, `flow_decide` (drops the branches it weighed),
  `flow_drop`, `flow_reopen`, `flow_ask`, `flow_resolve`, `flow_next`, `flow_complete`; written as Claude's with the
  session id. How an agent should write a flow belongs in a Skill Hub skill, not in the tool descriptions.
- **Checked**: 29 tests (core, view, timings); Gallery pages Flow · Story / 1,000 nodes / First run; a test Helm
  installed the dev-signed package from its inbox, an MCP client wrote a flow over the data folder's pipe, and the
  page showed it and resolved Claude's question by hand.
- **Found on the way**: the SDK check refused a tool's own second assembly (fixed in ToolHost: developer mode's
  Release… needs the next Helm release for it; CI builds helm-toolpack from the tool's tag, so it already has it).
- **Not yet**: Android on a phone, the global "left off" shortcut (needs an SDK addition), turning a Claude Code
  session into a flow from Helm's side, decisions pushed back into a running session, opening a node's session.

## P4 as built (2026-12-09, `feat/keyboard-tool`): Helm Keyboard

The first built-in tool moved to a package (Hùng: "tách helm keyboard ra 1 dạng tool riêng"). It is Windows only and
carries native code, which took two SDK additions (1.1, add-only):

- `IToolBackground` (`AddToolBackground<T>`): work while the tool is on. Helm starts it when the module is enabled
  (at start, or turned on), stops it when turned off, and on a new version stops the old one's before starting the new
  one's (`ToolPages.SetBackgroundAsync`, `HandOverAsync`). Starting a tool's background starts the tool (its services).
- `IToolFiles`: the package's `lib/` folder, for files that are not assemblies.
- tool.json `"native": { "<name>": "<project>" }`: CI publishes each NativeAOT project for win-x64 and win-x86 into
  `lib/native/<name>/<arch>/`, signed and hash-checked like the rest, never loaded as assemblies. `"platforms":
  ["windows"]` skips the Android package.
- A tool's settings store `"settings"` starts from `settings/<id>.json`, where Helm kept a built-in tool's settings.
  The synced data needs nothing: a built-in tool's collections were already named `<id>.…`.

The input method is split in two so updates reach open apps without a restart:

- **Shell** (`Helm.Tools.Keyboard.Shell`, `HelmKeyboard.dll`): the COM class Windows registers (same CLSID and profile
  as before). It loads the core named by `Program Files\Helm Keyboard\core.txt`, activates it with TSF's own thread
  manager and client id (so the core hears keys itself), and on the `CoreChanged` global compartment deactivates it
  and activates the new one (falling back to the old one if the new one refuses). Meant never to change
  (`ShellIds.Version`); it is registered again only when its file changes.
- **Core** (`Helm.Tools.Keyboard.Ime`, `HelmKeyboardIme.dll`, one folder per version under `core\`): the typing. A
  native DLL cannot be unloaded, so an old core stays idle in an app until it closes (a few MB).

Typing fixes found on the way (Hùng tried each in the Gallery and VS Code with a test install): IMM32 apps (Avalonia,
so Helm itself; VS Code) take a composition only once finished. A thread mouse hook hands the word over before a click
and posts the click again; every non-letter key is held, the word handed over, the key replayed. Chromium finishes a
composition late (a replayed Enter was dropped; waiting 100 ms worked but was felt), so in a `Chrome_*` window words
are typed as keys instead (Unicode keys; Backspaces and arrows with scan code 0 so the core knows its own). Typing as
keys in Avalonia flickered at every tone mark, so Avalonia keeps compositions.

## CLAUDE.md (added with P0)

Under "UI: one Avalonia codebase":

- A **new tool is a package**: `tools/<Name>/` (Core, UI, Windows, Android, Tests), referencing `Helm.Sdk` and the SDK
  set only; released with a `tool/<id>/v<version>` tag, never with a Helm release. See docs/tool-packages.md.
- Something a tool needs that the SDK lacks goes into `Helm.Sdk` (add-only) in a core release first.
- Develop a tool in dev mode (its data is a fork); never against real data.

## Removing a tool (SDK 1.2, 2026-12-09)

A package is a row of General → Tools like every built-in tool (Hùng: "coi nó là 1 dạng package giống các package
đang được build"): its version on the second line and a ⋯ menu with "Go back to" (every version kept on the device),
"Develop…" and "Remove…" (Hùng: "không có nút gỡ tool"). A package not in the menu (removed, or it did not load) keeps a
row without a switch. Removing asks first (`GlassDialogs`), then:

- the tool's background work stops and its `IToolRemoval` parts run (`AddToolRemoval<T>`, SDK 1.2, add-only): it
  undoes what it set up outside Helm. Helm Keyboard takes its input method off and unregisters it. A tool that is off
  is started for this;
- the store marks it removed (`state.json` `removed`). It stays in the menu until Helm restarts ("Keep it" undoes the
  removal and restarts its work); at the next start its version folders are deleted before anything loads;
- the updater leaves a removed tool out (`ToolUpdater.Plan`), so the index does not bring it back. "Install again"
  clears the mark and checks at once. Its data (sync collections, settings) is never touched.

## One run to stable, and tools leaving (2026-12-09)

Hùng: "anh không muốn build nhiều lần nữa". A tool.json may say `"channel": "stable"`: its Tool release then lists the
version as preview and stable in the same run (one build, one approval; Tool promote stays for tools without it).
Helm Keyboard does. The same run takes out of the index every tool whose source left the repository (no tool.json
under tools/ or samples/), with its packages (`helm-toolpack index-remove`, `ToolIndex.Without`); devices that have
such a tool keep it until it is removed there (⋯ → Remove…). The Hello sample (samples/Helm.Tools.Hello) was removed
this way with Helm Keyboard 0.1.4; the notes above that mention it are history.
Review (tools/Review, Claude reports in Helm) left the same way on 2026-12-30 (Hùng: "không dùng tool đó nữa"):
its source, its Gallery pages and docs/review-tool.md are gone; the notes below that mention it are history.

## SDK 1.3 (2026-12-09, `feat/review-tool`): what Review needs

Five additions, each a new type in the tool's services (add-only: no existing member changed):

| Type | What a tool gets |
|---|---|
| `IToolStorage` | A folder of its own on this device (`settings/<id>/files`; developer mode: `dev/<id>/files`), never synced. |
| `IToolBlobs`, `ToolBlob`, `ToolCollectionOptions.BlobReferences` | Large synced files on Helm's blob store (as Vault's documents): a record is sent after its files, a file no record names is collected. Developer mode: new files stay in the fork's own store (`SyncFork.Blobs`, never uploaded); files of copied records are read from the real store. |
| `IToolNavigation` | `Show(argument)`: the tool's tab in front (Helm brought up), then `Requested(argument)` for its view model. |
| `IToolWindows` | Windows of the tool's own on a PC (`ToolWindowHost`: Helm's icon and theme, size and place remembered per tool and kind in `settings/tool-windows.json`); one per key; all close when the tool is turned off, removed or reloaded. A phone: `IsSupported` false. |
| `IToolWebView` | A page from a folder: WebView2 (`Helm.App/Hosting/ToolWebPageHost.cs`) or Android's WebView, served at `https://tool-page.helm/` by `ToolWebFiles` (only files inside the folder, never through a junction or link; Helm runs elevated). No network unless `AllowNetwork`; links leave for the browser; no dev tools, downloads, pop-ups, permissions or host objects. `IsSupported` false without the WebView2 runtime. |

The platform lends windows and web views through `IToolPlatform` (implemented by `WindowsToolShell` and
`AndroidToolShell`). Tests: `tests/Helm.Tests/Tools/ToolSdk13Tests.cs`. Not checked by hand yet: a real window and a
real WebView2 page from a tool in developer mode (comes with Review P1); Android was not built on this PC (no
workload): CI builds it. Note: CI has no API-compat check of `Helm.Sdk` yet (§1 says it should).

## SDK 1.4 (2026-12-10, `feat/deploy`): releasing from Helm

`Helm.Sdk.Releasing.IReleaseGate` (+ `IReleaseBatch`, `ReleaseLine`, `ReleaseRun`, `ReleaseStep`,
`ReleaseApprovalResult`) is in the services of the tool with id `deploy` only, lent by the platform through
`IToolPlatform.Releases` (a PC). In developer mode it is the test repository's gate. Design, threat model and tests:
docs/deploy.md.

**SDK 1.6** (2026-12-25, add-only): `ReleaseLine.RerunOf` and `IReleaseBatch.RerunAsync` (a failed run again, with a new
pattern), `IReleaseBatch.ReadAsync` (GitHub reads with the batch's token, only the paths a release needs). An open batch no
longer closes at its last approval (docs/deploy.md). Release order: a Helm with SDK 1.6 first, then Deploy 0.1.7.

## Developer mode over MCP (2026-12-10)

`ToolDevMcpTools` (registered where developer mode exists, a PC): `tools_list` (read: each tool's version, developer
build, source, state, errors), `tool_dev_on(folder)`, `tool_dev_rebuild(tool)`, `tool_dev_off(tool)`. Turning it on
builds and runs a folder's code inside Helm with Helm's rights, so its consent request is High danger and elevated:
asked every time, even with "ask before every change" off and Helm not elevated, and never allowed for the session; the
prompt shows the folder. Tests: tests/Helm.Tests/Tools/ToolDevMcpToolsTests.cs.


## P5 plan (2026-12-23, `feat/novel-package`): Novel Reader

Hùng: "tách luôn helm novel thành tool riêng cập nhật độc lập với helm". Decided: **PC first** (Android keeps it
built in for now), **the VieNeu voice goes into the package**, the scraper fix of 23/12 (397ff19: novels.com.tw rate
limit, chapter list kept, in-text ads) ships with the package, not alone.

Size: ~21,700 lines (Core 11.7k, UI 4.6k, Windows 2.6k, Android 2.8k), ~45 uses of Helm.Core / Helm.Shell.

What the move needs, by what the SDK has today:

| Novel uses | Becomes |
|---|---|
| `ISyncedCollection`, `BlobStore` (novel texts), sync group | `IToolData`, `IToolBlobs` (1.3) |
| `ISettingsStoreFactory`, `Paths.Root` (models, cache) | `IToolSettings`, `IToolStorage` |
| `IMcpToolProvider` (novel_* tools) | `IToolMcp` (same tool names) |
| `IUiDispatcher`, `IUserNotifications`, `IClipboardService`, `IProcessLauncher` | `IToolShell.Post/Notify`, Avalonia's clipboard and launcher |
| `Helm.Core.Ui` (MotionClock…), `Helm.Shell.Services` (dialogs, navigation), `Helm.Core.Modules` (settings page) | **core**: move what is used into `Helm.Ui` / add to SDK (1.5) |
| `ICaptureTarget` (a held sentence → Vocabulary) | **SDK 1.5**: send text to another tool's capture |
| `Helm.Core.Downloads` (VieNeu model, resumable) | a private copy in the package, or SDK 1.5 |
| `Helm.Speech.Vietnamese` + onnxruntime (native `onnxruntime.dll`) | into the package; **core**: `ToolLoadContext` loads a package's native DLLs, the packer keeps `runtimes/win-*/native` |
| Vocabulary's `WordPronouncer` (from Novel) | Vocabulary without VieNeu pronunciation |

Ids: the tool id must be its data prefix, so **`novel`** (the module was `novel-reader`): settings
`settings/novel-reader*.json`, `cache/novel-reader/` (scraper profile, slow sites) and `models/vieneu-v3-turbo` are
moved once by the core release (no re-download, no second login).

Two places outside Helm use Novel's core, and its core can only change once (no second copy):

- **Android** keeps Novel built in, but its core is now the tool's (SDK-only). The core release adds a host for a tool
  compiled into the APK (`ToolInstance` from an `IHelmTool` instance, the same `IToolContext` as packages); Lens,
  MLKit and the background player stay in `Helm.Modules.NovelReader.Android` and reach the tool through its services.
  Android gets the package itself later.
- **Helm.Connector** (Fairy's MCP, headless) hosts the tool's agent part the same way, so `novel_*` keep working there.

Steps: **N0** core release (SDK 1.5, native DLLs in packages, built-in tool host, id/paths move) → **N1** `tools/NovelReader`
(Core, UI, Windows, Tests; Gallery) on PC in developer mode on test data → **N2** Android and Connector on the built-in
host → **N3** tool release `tool/novel/v0.1.0` + Helm release that drops the built-in PC module.

## P5 as built (2026-12-23, `feat/novel-package`): Novel Reader

- **`tools/NovelReader`**: `Helm.Tools.NovelReader.Core` (logic, SDK only), `.UI` (the one view, and `Demo/` for the
  Gallery and tests, on in-memory stand-ins), `Helm.Tools.NovelReader` (Windows entry `NovelReaderTool`: Windows voices
  and player, pickers, the web scraper), `Helm.Speech.Vietnamese` (VieNeu's G2P). tool.json id **`novel`**, windows only.
  ONNX Runtime and SkiaSharp are Helm's (Notes' search carries ONNX Runtime), so the package is 8 managed files.
- What the core needs from the app is `Host/NovelHost.cs` (IUiDispatcher, IClipboardService, IDialogService,
  IDeviceInfo, IProcessLauncher, INovelFolders: the names of Helm's services it used), given by each place it runs.
- **SDK 1.5** (add-only): `IToolDevice`, `IToolCapture` (a held sentence's words → Vocabulary), `IToolNotifications`
  (a notification that opens the tool), `IToolBlobCache` (Evict, Discard, IsPending, Uploaded) and the blob exceptions
  `ToolBlobUnavailableException`, `ToolBlobTooLargeException`, `ToolSyncException`, `Helm.Sdk.Mcp.McpArgs`, and
  `Helm.Sdk.Downloads` (`PinnedDownload`, moved from Helm.Core: Notes' model uses it too).
- **ToolHost**: `ToolMoves` moves a former built-in tool's files once before it starts (novel:
  `settings/novel-reader.json`, `settings/novel-reader/dictionaries`, `cache/novel-reader` with the scraper's Edge
  profile, `models/vieneu-v3-turbo` → `settings/novel[.json|/files/…]`); `BuiltInTool` + `ToolInstance.Of` run an SDK
  tool compiled into an app: **Android** keeps Novel Reader built in this way (`AndroidNovelReaderTool`, Lens and the
  player resolve from the tool's services), **Helm.Connector** hosts `NovelAgentTool` (store + MCP, no dictionaries).
- Dropped with the move (Hùng): Vocabulary's spoken words (YouGlish stays), the on/off switch inside Novel's settings
  sheet (General → Tools has it), cleaning up the audio folder of old versions.
- Checked: Helm.Tests 1688 pass (NovelPackageTests: the package starts through ToolInstance with its DI checked, its MCP
  tools answer, the old files move and the old settings read on), Novel's Ui tests pass, `helm-toolpack check` passes,
  Helm.App, Gallery, Connector and Helm.App.Android build; a test Helm installed the dev-signed package from its inbox
  and showed the page (UIA + PrintWindow). Not yet: Android on a phone, the scraper on a real site from the package,
  Novel's tests in a test project of the tool (they stay in Helm.Tests / Helm.Ui.Tests for now: they use Helm's real
  sync and ToolHost's adapters).
- Release order: a **Helm release** first (SDK 1.5, ToolMoves, no built-in Novel on the PC), then the tag
  `tool/novel/v0.1.0`. Between the two, a PC on the new Helm has no Novel Reader until the package arrives.
