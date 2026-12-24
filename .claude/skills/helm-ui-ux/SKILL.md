---
name: helm-ui-ux
description: Helm's look and feel for every UI change in Helm (Avalonia pages in Helm.Modules.<X>.UI and Helm.Ui, the shell around them, the Gallery demo). Use before designing, building, restyling or reviewing any Helm page, control, sheet, popup or animation, on PC or phone.
---

# Helm UI/UX

One frame, one world per tool, on Windows, Android, macOS and iOS. Every tool shares Helm's background, layout, controls,
type sizes and motion rules; on top of them **each tool has a theme of its own** (section 0). Built once in Avalonia (see
the repo's CLAUDE.md for where code goes). Tracker (`src/Helm.Modules.Tracker.UI/TrackerView.axaml`) is the reference for
flow, spacing and controls; Env Switch, Deploy and Novel Reader (`tools/`) are the references for a themed tool.

## 0. Each tool's own theme
Where this section and a later one differ, this one wins.
- **One theme per tool, never another tool's.** Taken: Env Switch = space (projects are planets, a switch is a ship's
  flight), Deploy = a port (a release is a cargo ship sailing to the Live lighthouse), Novel Reader = an ink-wash library
  pavilion (books on a shelf, misty peaks, a seal). A new or restyled tool picks a new one and is added to this list.
- **The theme tells the tool's story.** Its pictures show real state (which profile, which step, how far read), not
  wallpaper. Rich colour, pictures and movement are wanted; a plain page of grey cards is not enough.
- It must sit well on Helm's graphite background (and the light one): the shared backdrop stays, the theme lives in a scene, the
  cards and the accents. Reading areas (a chapter's text, a log, a form) stay calm.
- **Every popup wears the tool's theme too**: sheets, settings, confirmations, forms, the panel beside the text, menus,
  floating bars and their collapsed pills. A themed page that opens a plain Helm card is unfinished. When a tool is
  restyled, open each of its popups, on PC and phone, dark and light.
- How to dress a popup without touching Helm.Ui: `InkSheet` (Novel Reader) and `SpaceSheet` (Env Switch), called right
  after `Sheet.Show` and after a `GlassDialogs` question opens. They set the theme's own keys (`HelmSheetBackground`,
  `HelmEyebrow`, `HelmGlassStroke`, `HelmGlassStrokeStrong`, `HelmPillBackground/Foreground`, check box and slider keys) on the
  card for Dark and Light, and lay the picture behind the content. A switch needs a style on its template part
  `SwitchKnobBounds`: `BackdropTint` sets its colours on each switch. Open sheets through one helper of the view, so none is
  missed. A window of its own (Deploy's floating bar) takes the same keys in its resources.
- **A picture never covers a card's corners or stroke.** Clip it in an inner `Border` whose `CornerRadius` is the card's
  minus 1 (only the top corners when it is a header) with `ClipToBounds`; the card itself keeps its stroke. In code
  bind that radius to the card's, never read it once: a sheet just opened still has radius 0 (its corners come from the
  theme a moment later). Draw the stroke **over** the picture (a `Border` on top with only the stroke; the card's own is
  off): under it, the picture eats into the corners and they look thinner than the plain ones. Zoom into all four corners of the screenshot, on PC and phone.
- A big shadow (`HelmHeroShadow`) needs free page around the card: with another card right under it, it is cut at the page's
  edge and shows as a dark band between the two. Then use `HelmGlassShadow`.
- What can be done with a thing sits **on** the thing (a book's buttons on its cover), not in a loose row under it.
- Pictures never sit under a button or text they make harder to read, and never take clicks (`IsHitTestVisible="False"`).
- **Text to read stays plain**: the painted part of a reading page is its head (title, chapter); the text, its colours and
  its background are Helm's own, easy on the eyes.
- A theme's colours are named in one place of the tool (its drawing or sheet class), each with a dark and a light value;
  pages still use only theme keys. Text keeps a contrast of 4.5 : 1 on the scene.
- Art is drawn in code (a small `Control` with `Render`): no bitmaps to ship, sharp at every scale. Movement runs on
  `MotionClock.Run` and **comes to rest** (a few seconds after the page opens, a change or a hover); see section 6.
- Labels stay plain: a theme never renames a thing so that its meaning has to be guessed (the button says "Release", not
  "Set sail").
- A file made from a Lucian UX/UI element keeps its licence comment.

## 1. Flow first
- A page reads top to bottom in the order the user works: **where** (which list / item) → **add** → **do** → **done**
  (folded away). Calendar, reports, settings sit behind tabs or a gear, never in the main flow.
- One main action per area. After an action, put the user on the next step (a new list opens with the cursor in
  "Add a task").
- First run: one wide card that shows the steps (1 · 2 · 3), only step 1 active, one button.
- Empty states say what to do next and point at it ("Add the first task above" with an arrow).
- No decorative "featured" cards when items are equal (no "Up next" hero for an unordered list). A hero is right when one item
  really comes first (Novel Reader's "Continue reading").
- Tabs replace everything under them, from the page title down, and scroll to the top.
- Content page ↔ settings: a gear on the content page opens the tool's settings as a **sheet over the page** (no
  navigating away; Done / X closes it). Tracker: `TrackerSettingsView`. A tool that has moved has **no separate
  settings page**: its `SettingsPageType` is its content page (Home → Utilities and search open that), and the sheet holds
  the tool's on/off switch as its first card.
- Confirmations (delete…) are `GlassDialogs` (a `Sheet`): the question, what happens, Cancel + the action as a pill. A
  view model gets it through `IDialogService`; the view swaps it in (`viewModel.UseDialogs(new GlassDialogs(() => this))`).
  Never the OS dialog. A themed tool dresses it like its other sheets (section 0).

## 2. Surface
- Background: `core:Backdrop` behind every glass page (spec: `Helm.Core/Ui/BackdropSpec.cs`, the only place for its
  colours). Dark graphite (#15171C → #0B0C0F) with four faint corner glows in the Helm icon's colours: blue #0077F2
  top left, sky #06AEFF bottom left, cyan #00C6E0 top right, teal #00CFC0 bottom right; they stand still
  (never animate the backdrop: a moving background repaints every card and shadow on the page each frame, and made every
  page and tab switch sluggish, worst on a phone). Light theme: the same over #F7F8FA → #ECEFF3.
- In the PC app the same background covers the whole window behind `ShellView`; on Android it covers the screen behind the
  app bar (`MainView`), and the app bar (menu, title, bug, sync) stays on every page, full pages too. No panel, border or divider between shell and page:
  the tab bar is one borderless pill (`SubtleFillColorTertiaryBrush`) with pill tabs.
- Cards: `Border.glass` (radius 12, glass fill, thin stroke, soft shadow); `.glass.hero` (radius 16) for the one big
  card (first run). Sheets/dialogs: `Border.sheet` / `HelmSheetBackground` (solid, radius 26, 28 on top of a phone sheet, stroke): a floating card is more rounded than the cards under it, never sharper. Popup lists: radius 12.
- **Stacked cards sit on the page, they are not smudged onto it.** The card shadow (`HelmGlassShadow`, `HelmLiftShadow` on
  hover) is three layers: a tight contact shadow, a short soft one under the bottom edge with a **negative spread** (it
  never reaches into the gap between cards) and a thin light edge on top (`inset 0 1 0 0`). Never a wide dark blur
  (`0 8 24 0 black`): in a list it fills the gaps and shows as a black band under every card. Hover changes the
  shadow layers one for one, so the transition is smooth. Hero and sheets keep the big shadow (`HelmHeroShadow`).
- **A scrolling list keeps room for its scrollbar and shadows**: a `ScrollViewer` inside a column has `Padding="0,0,14,14"`,
  so the bar never touches the cards and the last card's shadow is not cut off. (A page-wide scroller needs it only
  when the page margin is under 16.)
- **A scrollbar never lies on what it scrolls** (this bug came back many times). The bar floats over the right edge of the
  content, so every scroller inside a card or sheet leaves it a lane: `Padding="0,0,14,0"` on the `ScrollViewer`, or on
  the `ListBox` itself (its rows, their hover and selection end before the bar). `ScrollBarRoomTests` (Helm.Ui.Tests) opens
  every Gallery page at phone and PC width and fails when a bar touches a row, a card or text: add a new list or sheet to
  the Gallery **with enough rows to scroll**, so the test sees it.
- **One slim scrollbar everywhere** (`HelmTheme` styles every `ScrollBar`): a 10 px lane with a 4 px rounded thumb in
  `HelmSecondaryText` at 35 % opacity (70 % on hover, 90 % pressed), a see-through track, no auto-hide. Never Fluent's
  expanding bar (it grows a wide dark track under the pointer, which looks heavy on a glass page) and never a per-page
  scrollbar style: change the theme, not the page. A page that hides its bar says so (`VerticalScrollBarVisibility="Hidden"`).
- **A scrolling list never ends in a hard cut through a card.** Where it meets something fixed (the search bar above it, a
  sheet's edge) put `core:ScrollFade.Enabled="True"` on its `ScrollViewer`: the edge fades over ~22 px while there is
  more to scroll to, and nothing fades at the very top or bottom, so the first and last card keep their edges. Sheets
  do it already. A bar that stays above a list (Vault's search + add) is **sticky**: the `ScrollViewer` fills the whole
  area with `Padding` top = the bar's height + 10, the bar sits over it (`VerticalAlignment="Top"`, solid
  `HelmSheetBackground`), so the cards slide under the bar. Never put the bar in a row above the scroller: the cut then
  floats in the empty gap under the bar.
- Colours only from HelmTheme keys: `HelmGlass`, `HelmGlassHover`, `HelmGlassStroke`, `HelmGlassStrokeStrong` (the
  chosen thing), `HelmEyebrow` (teal accent text), `HelmPillBackground/Foreground`, `HelmSecondaryText`,
  `HelmDanger`, `HelmSuccess`. Never a raw hex in a page: a tool's own colours come from its theme class (section 0).

## 3. Type
- `TextBlock.eyebrow`: the small-caps accent line above a title (date, "START HERE", a field's name), via
  `core:UpperCase`.
- `TextBlock.display`: the page title (34, 28 on a phone). `head` for section heads, `muted` for second lines.
- Overdue / danger text `late` (HelmDanger). Done items struck through and muted.

## 4. Buttons and inputs: one rule
- **Radius 10, height 40** for every button and input (36 for small actions inside a card). Round only for a day in a
  calendar.
- Three buttons: `pill` = the one main action of an area (bright, filled); `ghost` = secondary (thin stroke);
  `chip` = an icon or option button (thin stroke; `.selected` / `:checked` = stroke strong + accent text).
- Inputs: `TextBox.glass`, `ComboBox.glass` (its list is a rounded floating card, chosen row in accent text, no blue
  fill), `core:DateTimeBox Classes="glass"`. A text box inside a glass card that is itself the field: `TextBox.bare`.
- Every icon-only button has `AutomationProperties.Name` and a tooltip.
- **Fields fill the row.** Inside a form or card a field is full width, or equal columns sharing the row; nothing sits
  left-aligned with a gap beside it. A `WrapPanel` is only for chips and buttons, never for fields. On a phone the
  usual arrangement is the longest field on its own line, then two equal columns (Grid positions set in code from
  `OnSizeChanged`, as `OptionsGrid` in TrackerView).
- Round things stay round: a button in a pill (the tab bar's +) has `CornerRadius` = half its height, so its hover never
  squares off the pill.
- A row's tap area (`Button.rowhit`) has no look of its own: the whole card lights up (`Border.glass.lift`).

## 5. Layout: one view, PC and phone
- One adaptive view; below 720 px the view gets class `narrow` (set in code from `OnSizeChanged`). Select it with
  `:is(UserControl).narrow …` (a plain `UserControl.narrow` selector never matches the view's own type).
- Phone: actions are icons in one row (labels `TextBlock.label` hidden), side-by-side things stack, lists of cards go
  two by two or scroll sideways with the scrollbar hidden. The tabs and the gear sit beside the counts on PC; on a phone on
  their own line under them, **on the left** (every page the same). A bar of buttons on a phone puts the search on its
  own full-width row, the buttons under it (Scratch): never squeeze a search between buttons.
- **Text never runs out of its card.** Text beside an icon or a button is in a `Grid` with an `Auto,*` column (the text in
  the `*` column, `TextWrapping="Wrap"`), never in a horizontal `StackPanel` (a StackPanel gives its children
  unlimited width, so a long sentence is cut at the card's edge). Check every message and warning at Phone 390.
- Every floating card (date picker, settings, confirmation) is `Sheet.Show(anchor, body)`: a card in the middle on PC, a
  sheet from the bottom on a phone. It opens over the nearest ancestor with class `screen` (the Gallery's phone frame)
  or the window, keeps the page's light/dark, and grows into place. A pop-up that a view model drives (Habits: marking a
  day → celebration → reason for skipped days) is ONE sheet whose content follows the view model, and a question that
  must be answered passes `canClose` (a tap outside, Escape and Back then leave it open). Old WPF scrim + card pop-ups
  (an adorner over the page) are not kept: move them to a sheet.
- Gallery `--shot <folder> [--only <text>]` saves every page at phone and PC size, dark and light, sheets included: check
  a page from the PNGs without opening a window on the desktop.

## 6. Motion: never static, never in the way
- Things grow into place (popup scale ~0.94 → 1 with opacity, 260 ms, cubic ease-out), not a plain fade:
  `core:Motion.EnterOnShow="True"` on anything shown again inside a page (tabs, folded sections, an opened task, edit forms, option
  rows, messages); add `core:Motion.FromTop="True"` for a section opening under its header. `Motion.Enter(control)`
  in code (a list just picked, a sheet: phone sheets grow from the bottom edge). `Classes="enter"` for first load.
- **A whole page never grows or fades as a whole** (a page in the shell sits in a child window with nothing behind it:
  black shows at its edges). A page opened in the shell fades in: `Motion.EnterPage(page)` keeps its `core:Backdrop`
  still and fades what is on it in, 150 ms (`ShellView` does it). No blur or other effect over a whole page: it made
  every tab switch stutter. Motion stops every animation once its time is up, so nothing is left at 0.9999.
- **Motion pipeline: lots of motion, never a lag.** Every frame redraws only what moves; a page at rest draws nothing.
  - Animate only opacity and transforms (scale, rotate, translate). Never a size, a margin or a padding: that lays the
    whole page out every frame. Lay out once and slide the layer (`Motion.SlideFrom`), or scale it.
  - Anything that goes on (a glyph turning, a placeholder breathing) runs on the compositor: `core:Motion.Spin` /
    `core:Motion.Pulse`. Never a style animation with `IterationCount="INFINITE"` (it sets a property on the UI thread
    every frame, also while hidden). Loops stop by themselves while hidden.
  - Motion a control draws itself (a jar's water, a goal's fill, confetti) asks `MotionClock.Run` for frames and says
    when it rests; never a fast `DispatcherTimer`. Keep it in a small control of its own (only that control is drawn
    again) and let it come to rest (a jar's waves move ~2.5 s after a change, then stop).
  - Never animate the backdrop or anything large behind content (a tool's scene is a small control of its own that comes to
    rest), and no effect (blur, shadow growth) over a large area. A big
    layer that fades (a page) is a `BitmapCache` while it fades (`Motion.EnterPage` does it), and only then.
  - Moving things use `RenderTransform`, never `Canvas.Left/Top` or margins (no layout while they move).
  - Check it: Ctrl+Alt+Shift+R (or General › Help & troubleshooting › Show what is redrawn) flashes what each frame
    draws, with the frame rate. A turning glyph flashes the glyph only; a page at rest flashes nothing. `MotionRulesTests`
    (Helm.Tests) and `MotionPipelineTests` (Helm.Ui.Tests) keep the rules.
- ComboBox lists grow open from the top (`ComboBox.glass:dropdownopen` style) and open under the field with the left
  edges lined up (`Placement=BottomEdgeAlignedLeft` on its Popup; the default centres a list wider than the field).
- Disclosure arrows point **right when closed, turn a quarter to point down when open, and turn back**: a
  `ChevronRight` in a `Panel.turn` with `core:Motion.Turn="{Binding IsExpanded}"` (never an arrow that flips up). The
  tick ring pops when a task is done.
- Hover: cards light up and cast a deeper shadow (Background + BoxShadow transitions), no movement.
- **Avalonia 12 pitfalls**: transform strings in a Setter (`"translateY(-2px)"`, `"rotate(180deg)"`) do nothing; use
  transform objects (`<ScaleTransform/>`, `<RotateTransform/>`) and animate their properties
  (`ScaleTransform.ScaleX`, `RotateTransform.Angle`). Once a transform is animated, Avalonia replaces RenderTransform
  with its standard TransformGroup: code must accept a group. A selector list mixing a control and a
  `/template/` part fails to compile: write two styles.

## 7. Reference components (copy these, do not reinvent)
- **Page frame**: `core:Backdrop` + ScrollViewer + StackPanel. Margin 40,28 on PC, 16,18 on a phone. Spacing scale
  8 · 12 · 16 · 22 · 28; between a title and what follows 16–22.
- **Top bar of a tool**: left the eyebrow line (counts only, no date: hidden when empty; wraps on a phone); right the segmented tabs
  (`RadioButton.seg` in a small glass group: the chosen one lighter and bold) and the gear (`chip`). Tab changes use
  `IsCheckedChanged`, so keyboard and screen readers work too.
- **List switcher**: a row of `Button.glass` cards (initial tile, name, "n open · n overdue" with overdue in
  HelmDanger); the open one has the strong stroke; "New list" is a `ghost` at the end; the row scrolls sideways with its
  scrollbar hidden. Under it the list's `display` title and a `muted` summary.
- **Quick add**: one glass card, a bare text box ("Add a task — press Enter"), an options `chip` (toggle) and a `pill`
  "+" button (40 × 40). Options (date, priority, repeat) open under it in the `OptionsGrid` and only show what applies.
- **Task row**: `Border.glass.lift`; left the round tick (ring 22, fills green with a pop when done); title 15; tags
  (`Border.tag`: Urgent red, High accent, In progress green, step count) then the details line (overdue in red); notes
  max 2 lines; a right-pointing chevron that turns down. Tapping the text opens it: "+ Add a step" (bare box), one row
  of `act` buttons (Start, Split into steps in accent, Edit, Link a note, ↑ ↓, Delete in HelmDanger), and the inline edit
  form (all fields `glass`, Save `pill`, Cancel `ghost`). Done tasks sit under a folded "Done" header.
- **Managing things (lists, folders…) lives in the settings sheet, fully**: a "Lists" card with one row per list (tile
  with its initial, the name as a `glass` field you edit in place and save on Enter or leaving it, a `secondary` line
  "n open · showing now", a red trash `chip` that asks first), then a field + `pill` "Add list". Do not leave a lone
  "delete this …" button for the current item. On a wide screen the page itself has no "New list" button (it is added
  in the settings); a phone keeps a quick "New list" at the end of the list row.
- **Settings sheet** (`TrackerSettingsView`): header = eyebrow (the tool's name) + "Settings" 22 semibold + a close
  `chip`; then one `Border.glass` card per subject (lists, display, reminders, export), each with a `head` title;
  buttons inside a card fill its width (one button: full width; two: equal columns) and are never left-aligned with a gap;
  a setting is its name and a `secondary` explanation on the left and a switch on the right, or a label above a full-width
  `glass` field; a dependent setting is disabled while its switch is off; a destructive action is a `ghost` with a
  red icon and text and a `secondary` line saying what it removes; the bottom is one full-width `pill` "Done". Order:
  what is about the current thing first, then display, reminders, export. Platform-only settings (the Android widget) show
  only on that platform.
- **Date picker** (`DateTimeBox`): the field's name as eyebrow, the chosen value as a sentence (20 semibold), quick-pick
  chips (Today, Tomorrow, This weekend, Next week; for past things Today, Yesterday, 2 days ago), the month with round
  days (today ringed in teal, chosen day filled like a pill, other months faded), the time as chips (No time, 09:00 …) plus
  hour and minute fields, footer: Clear (`ghost`, only when the value may be empty) left, Cancel `ghost` and Done `pill`
  right.
- **Confirmation** (`GlassDialogs`): title 18 semibold, a `secondary` sentence saying what will be removed and what stays,
  Cancel `ghost` + the action `pill` on the right; the action is named by its verb ("Delete"), never "OK".
- **First run**: eyebrow "START HERE", a title, three step cards (the first outlined, the rest faded), one pill that
  fills the card's width with its label centred (the same on PC and phone).
- **Calendar**: month grid of `glass` cells (round only inside the date picker), dots for what is due (red overdue,
  amber debts, faded done), week view as rows; the chosen day's tasks under it with a quick add.
- **Insights**: numbers in `stat` (26 semibold) in glass cards, then bars in the accent colour.

## 8. Writing
- **Tools speak Vietnamese** (since 2026-12-24): every word a tool shows (buttons, tips, accessible names, empty states,
  messages, errors a person can meet, notifications, file pickers, demo data). Short, sentence case, no pronoun for the user.
  Older English pages (and the English examples in this file) are turned when the page is next worked on. The eyebrow line is
  upper case via `core:UpperCase`.
- Stays as it is: tool names (Novel Reader, Env Switch), words the user knows as terms (build, commit, repo, preview, stable,
  token, pinyin), file names, logs, and **what agents read over MCP** (descriptions, codes: send the enum, never the screen's word).
- Same thing, same word: tủ sách, chương, mục lục, tên riêng, tải từ web, nghe đọc, bìa; lô, bến, phát hành, lên stable; Hủy, Đóng,
  Xong, Lưu, Xóa, Cài đặt, Thử lại. "Xóa" deletes for good, "Bỏ" takes away something that can be put back.
- Vietnamese is longer than English: check Phone 390 again after turning a page.
- Placeholders say the action and the key ("Add a task — press Enter"). Empty states say what to do next and point at it.
- A question names the thing ("Delete this task?"), then one sentence says what is removed and what stays.
- Vietnamese typing must work in every text field (Helm Keyboard): use the shared `TextBox`, never a custom one.
- A search box searches as you type: bind `core:TypingText.Text="{Binding Query}"` instead of `Text` (Helm Keyboard keeps
  the word being typed out of `Text` until a space or Enter; TypingText includes it).

## 9. Inside the PC app
- `Helm.App` is pure Avalonia (no WPF anywhere): the window holds `Helm.Shell.UI`'s `ShellView`; a tool's page comes
  from its module's `CreatePage()`.
- PC-only wiring lives in a `Windows<X>PageHost` in the tool's Windows project: clipboard through `WindowsClipboard`,
  file pickers through `DesktopWindows`. The view itself stays in `.UI`.
- Popups are drawn inside the page (`OverlayPopups`); the view scrolls itself.

## 10. Demo and check
- Show the demo and wait for the user's OK before committing a UI change.
- Every popup is a Gallery page too, so `--shot` checks its corners, stroke and colours.
- Demo in Helm.Gallery (`scripts/gallery.cmd`): the real view with fake data, never an HTML mock-up or a demo-only
  copy. Check Phone 390, Tablet 800, PC; dark and light; tool off.
- Then in a test Helm (`Helm.exe --no-elevate --allow-multiple --data-dir <scratch>`) to see it with the whole app.
  Never send keys or clicks to the user's desktop; drive test windows with UI Automation, capture with PrintWindow.
- Headless tests in `tests/Helm.Ui.Tests` for behaviour (tabs, visibility, transforms' targets).
