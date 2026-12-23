# Helm

## UI: one Avalonia codebase (no WPF)
- Goal: one UI codebase for Windows, macOS, Android and iOS on Avalonia; per-page demos without building all of Helm.
- Per tool: logic in `Helm.Modules.<X>.Core` (portable, no UI types); views + view models in `Helm.Modules.<X>.UI`
  (Avalonia, shared by every platform); only OS-specific code (Win32, Android widgets/services/notifications) in thin
  platform projects.
- New feature or new page: build it in Avalonia in the tool's `.UI` project, one adaptive layout (narrow = phone,
  wide = PC) in the same view.
- **No WPF or WinForms, anywhere (since 2026-11-26 Helm on Windows is an Avalonia app). Never write a second,
  platform-only copy of a view.**
- Shared base: `Helm.Ui` (theme `HelmTheme`, shared controls, `PageFrame`; every platform references it),
  `Helm.Ui.Windows` (Windows-only Avalonia pieces: `HotkeyBox`, corner and floating windows, `DesktopWindows` pickers),
  `Helm.Gallery` (`scripts/gallery.cmd`), headless tests in `tests/Helm.Ui.Tests`. A shared control goes in `Helm.Ui`,
  never copied into a platform project.
- The PC app: `Helm.App` is an Avalonia desktop app; the shell (menu, tabs, title bar) is `Helm.Shell.UI`'s `ShellView`;
  a Windows tool implements `IHelmModule.CreatePage()` (its `.UI` view + a `Windows<X>PageHost` for what only Windows
  does). Clipboard: `WindowsClipboard`; pickers: `DesktopWindows`; sounds: `WindowsSounds`.
- Before moving, fixing or redesigning code that is switched off (a tool not registered, a page off the menu), ask
  whether to keep or delete it.
- `docs/new-tool-prompt.md` may still describe WPF + separate Android pages: where it conflicts, this file wins.
- UI demo: demo a new or moved page in `Helm.Gallery` (the real view + fake data, one line in `GalleryPage.All`)
  instead of a local HTML page.
- Prototype of Gallery + a shared page: `C:\tmp\hgallery` on the work PC only, not in git.
- Do not re-propose Flutter: its desktop multi-window API is still experimental; revisit only when it is stable on
  Windows and macOS.

## Tool packages (since 2026-12-08, design: docs/tool-packages.md)
- A **new tool is a package**: `tools/<Name>/` (Core, UI, Windows, Android, Tests), referencing `Helm.Sdk` and the SDK
  set only (never Helm.Core or a module project); released with a `tool/<id>/v<version>` tag, never with a Helm
  release. Built-in tools move to packages only when they are next worked on.
- Something a tool needs that the SDK lacks goes into `Helm.Sdk` first, **add-only** (never change or remove a public
  member), in a core release.
- Develop a tool in developer mode (General → Tools → Develop…, or over MCP `tool_dev_on(folder)` / `tool_dev_off(tool)`,
  which Helm asks Anh for every time: builds on save, reloads in place, works on a copy of the tool's data that never
  syncs); never against real data, unless Anh chose the real data for that tool (`tool_dev_on(folder, real_data)`;
  Anh chose it for Novel Reader on 2026-12-23).
- A package tool's folder has a `tool.json` (id, version, projects). Release it with the DEV band's Release… or a tag
  `tool/<id>/v<version>` (CI: `tool-release.yml`, approval in Actions, preview first; `tool-promote.yml` makes it
  stable). Packages and the index live on the branch `tool-packages` (CI writes it; releases are immutable). Never
  put a tool package in a GitHub release.
- A test Helm: `--no-elevate --allow-multiple --data-dir <scratch> --test-offscreen`, with only the tool under test
  turned on in `<scratch>/settings/general.json` (a fresh data folder turns every tool on, Keyboard's hook included).
