# UI design brief — Batch F redesign

Written 2026-09-12 from my screenshots (the in-game Hero panel next to our overview and Tracked windows),
the Blish HUD docs, and Blish's v1.3.0 source where the docs are silent. Revised 2026-09-13 after two
rounds of mockups. I chose direction B (cards, bolder) for the Wisp window, the minimal Target List with
an Inspector pane for detail, and the naming in §8. This is the brief Phases 38–45 were built from.

Status: built as Batch F and confirmed in-game 2026-09-13 (phase records in `docs/COMPLETED.md`). It's
kept as the design rationale, not as a to-do list. Everything marked *measured* or *verified* was.
Everything marked *proposed* was a matter of taste that I could veto at the batch load-test. Pointers
to BACKLOG, PLAN and later phases describe the plan as it stood on 2026-09-13. Some of those items have
since moved, closed or been retired (Phase 36, for one), and the bearing arrow in §6 wasn't built.

The complaint, in my words: text feels grainy, there's too much wasted space, textures feel low-res, and
the whole thing feels old. The reference is the in-game achievement panel, which is clearer, elegant and
still clean. The second-round brief, also mine: go further than "the same with tweaks", and make it
visibly a hunter rather than a tracker. The design that came out of it puts where and how far on the card,
alongside progress.

---

## 1. What causes each complaint

### 1.1 Grainy text — a platform limit we can only soften

*Verified against Blish v1.3.0 `ContentService.cs` and `GraphicsService.cs`.*

- Blish ships Menomonia as pre-rasterised bitmap fonts (`fonts/menomonia/menomonia-<size>-<style>`) at
  sizes 8, 11, 12, 14, 16, 18, 20, 22, 24, 32, 34, 36. Regular, Bold and Italic exist for 11–18. Bold
  also exists at 20, 22, 24 and 36. The accessor is
  `GameService.Content.GetFont(FontFace.Menomonia, FontSize.SizeNN, FontStyle.Bold)`, and
  `DefaultFont12/14/16/18/32` are just Regular shortcuts.
- The whole overlay is drawn through one scale transform:
  `UIScaleMultiplier = DPI ratio × interface-size ratio`. The interface-size ratio is Small 0.810, Normal
  0.897, Large 1.000 and Larger 1.103. Text is crisp only at Large / 100 % DPI. At any other setting,
  every glyph is rasterised at its nominal size and then resampled.
- I run Small at 100 % DPI (confirmed 2026-09-12, and *measured*: the Tracked window is 350 px in code and
  284 px in the screenshot, and 350 × 0.81 = 283.5). So every module's text on my screen is shrunk 19 %
  after rasterisation. The game's own panel rasterises for the chosen size, which is why it's crisp.
- We can't ship a font. `ContentsManager.GetBitmapFont(ttfPath, size)` exists only on Blish's dev
  branch. In v1.2.0 and v1.3.0 the one-argument overload throws `NotImplementedException`. When a Blish
  release carries it, this brief's font choices should be revisited (BACKLOG has the note).
- Two of our own habits make it worse:
  1. No shadow. The Hero panel's text has a 1 px dark shadow and ours has none, which accounts for most
     of the "thin and grey" look. Compare "Misty Leap" with "A Sampling of Snargle" at 4× zoom.
  2. Stroke on small text. `AchievementButton` draws the progress text with `stroke: true`, which Blish
     implements as eight black copies around the glyphs. Downscaled, that's a fuzzy halo (the green
     `3 / 4`).

What we do: step sizes up (14 → 16 for titles, 18 Bold for the progress numerals), use shadow instead of
stroke, set a floor of 14 with nothing smaller anywhere, and use Bold where the game uses weight. That's a
visible improvement, but not game-crisp. No redesign can make it game-crisp on Blish 1.3.0.

### 1.2 Low-res textures — the window frame is being stretched

*Verified against `AchievementOverviewWindow.cs`, `AchievementTrackWindow.cs`, Blish `WindowBase2.cs`.*

- `WindowBase2.ConstructWindow` computes width and height ratios from the background texture, and
  `PaintWindowBackground` draws the whole texture into `BackgroundDestinationBounds`. It's a plain
  stretch, with no tiling and no 9-slice. The overview window is built on asset 156006's 900×640 region
  and then sized up to 1200×1100. In my screenshot it's ~1.4× vertically and ~1.0× horizontally. The
  Tracked window does the same to a 350×600 `background.png`.
- The title bar, exit button, emblem, corner and tab textures are drawn at native size. They aren't the
  problem, and they're what makes it look like a GW2 window. Keep them.
- Card icons: `DetailsButton` draws its icon at 64×64 from render-service icons that are 64×64, which is
  fine. The Hero panel's icons are bigger and cleaner because the game has its own high-res versions.
  Draw ours at 64 or smaller, never larger.

### 1.3 Wasted space — fixed heights and a button stack

- `DetailsButton`'s layout is fixed. A 35 px bottom band plus the 112 px card height means ~40 % of every
  card is chrome. Two columns of 112 + 8 px gutter for 10 cards is 600 px before headers.
- The overview window opens at a clamped fraction of the screen regardless of content (old Phase 40's
  brief, now Phase 42).
- The Tracked window's full mode spends 150 px (five × 30 px buttons) before the first achievement, and
  its per-achievement icon column is 32 px wide for 16 px worth of glyph.

### 1.4 "Feels old" — it's `DetailsButton`

It's Blish's 2019 control, imitating the old in-game achievement row: vignette fill, crest, black
translucent background, everything fixed. The Phase 40 card control replaces it.

---

## 2. Tokens — `UiStyle`, one place (Phase 39)

This extends `GuidanceStyle` (`Models/Guidance.cs`) rather than starting a second palette. `GuidanceStyle`
becomes a nested or adjacent member of the same static class, so every colour and font role has one home.

| Role | Value | Notes |
|---|---|---|
| `TitleFont` | Menomonia 16 Regular | card title, Track panel title, section headers |
| `NumeralFont` | Menomonia 18 Bold | progress `x / y`; the game gives the number the weight |
| `BodyFont` | Menomonia 14 Regular | Next line, meta, compact rows; the floor: nothing below 14 |
| `HeaderFont` | Menomonia 18 Regular | the Here header line |
| `TextPrimary` | `Color.White` | with `ShowShadow = true`, `ShadowColor = Black * 0.8` |
| `TextSecondary` | `Color(200, 200, 200)` | section labels, meta, "Also on this map" |
| `TextMuted` | `Color(150, 150, 150)` | hidden-card dimming, disabled |
| `Accent` | `ContentService.Colors.ColonialWhite` | the GW2 cream used by window titles; headers, hover |
| `ProgressFill` | `Color(120, 170, 220)` | default bar; today's `DefaultBarColor` in the Track window |
| `NearDone` | `Color(212, 175, 55)` | unchanged from `NearDoneFillColor`; gold at 75 %+ |
| `Complete` | `Color(120, 200, 120) * 0.35` | same intent as today's green tint |
| `CardBackground` | `Color.Black * 0.40` | flat; the Hero panel's rows are a dark translucent |
| `CardBackgroundHover` | `Color.Black * 0.28` | lighter on hover, like the game |
| `CardBorder` | `Color(238, 233, 217) * 0.12` | 1 px hairline, cream-tinted rather than white |
| `WindowBody` | `Color(12, 11, 9) * 0.84` | warm black, see §4 |
| `Rank` | `Color(143, 138, 124)` | the rank numeral and "no route on this map" |
| `PipDone` | `TextPrimary` (`NearDone` gold at 75 %+) | objective pips, §3 |
| `PipTodo` | `Color(238, 233, 217) * 0.16` | |
| `StepDone`, `StepTicked` | `Color(60, 110, 65)`, `Color(50, 95, 160)` with a white number | chip confirmed by the game, or ticked by the player, §7 |
| `SectionFont` | Menomonia 14 Bold, `TextSecondary`, +1 letter-spacing | section labels; Menomonia has no small caps |
| `Gutter` | 8 px | between cards and rows (unchanged) |
| `CardPadding` | 8 px | inside the card |

Rules:

- Shadow, never stroke, below 20 px.
- No `Color.Gray`/`Color.LightGray`/`Color.LightGreen` literals left in UI code after this batch. Every
  one becomes a token.
- Guidance colours stay as Phase 26 settled them (glyph, word and colour; trail-only is neutral).
- Colour is never the only carrier of a state. The tier is also a glyph and a word, and a manual tick
  also has a white number and its own tooltip.

---

## 3. The card — `AchievementCard` (Phase 40) — direction B, chosen 2026-09-13

Modelled on the Hero panel's "Nearly Completed" row, then taken further: rank, place and distance, and the
achievement's shape (its bits) are all on the card. Two columns.

```
┌──────────────────────────────────────────────────────────┐  height 92, 2 px tier-colour top edge
│ ┌──────┐  2  Lost Lore                                  x │  title row: rank · title (ellipsised) · hide
│ │ icon │     Arborstone · 172 m                           │  place row: sector · bold distance  (or
│ │  56  │                                                  │  "no route on this map", muted)
│ └──────┘  8 / 11  ▮▮▮▮▮▮▮▮▯▯▯          ~ Route   👁       │  numerals · pips · badge · eye
└──────────────────────────────────────────────────────────┘
   8 px pad · icon 56 (64 source, never upscaled) · 10 px · text column · 10 px pad
```

- **Height 92** (was 112): three lines of about 20 px plus 8 px padding. One fixed height, and
  `CardLayout.CardHeight` follows it. *(Proposed; 88 if the third row has slack.)*
- **Tier edge:** a 2 px top border in the guidance tier's colour (`GuidanceStyle`), and the hairline
  `CardBorder` otherwise. The word badge stays too, so colour is never the only carrier.
- **Rank:** the card's position in the ranked Here list, in `Rank` colour and `BodyFont`, left of the
  title. It says "this is a capped, ordered list" without a sentence. It isn't shown in the Achievements
  category view, which isn't ranked.
- **Title:** `TitleFont`, `TextPrimary`, ellipsised to the column width as measured with the font in use
  (`StringUtils.TrimNameToWidth` against the actual `BitmapFont`). One line. This retires the Phase 33d
  two-line trim. Only the hide glyph shares the title row.
- **Place row:** `BodyFont`, `TextSecondary`. It shows the sector name from the nearest remaining
  objective (Phase 29's sector data) and its distance in Bold `TextPrimary`, for example
  `Arborstone · 172 m`. When nothing can place the achievement, it shows `no route on this map` in `Rank`
  colour. This is the line that makes it a hunter card. It costs one `INearestObjectiveService` lookup per
  candidate (ten, cached). Measure the first paint on a 10-card map before it becomes the default; BACKLOG
  has the note. There is no bearing arrow on the card (0.10.0 removed the one 0.9.1 added). Arrows are on the Target List
  (guide heading and rows, §6) only; the Inspector has none (0.15.0).
- **Numerals:** `NumeralFont`, `x / y`, in `NearDone` colour at 75 %+ and `TextPrimary` otherwise. When
  the achievement is done, "Complete" in `Complete`-green text replaces the numerals.
- **Pips:** one per bit, 4 px tall with a 2 px gap, filling the space between the numerals and the badge.
  They use `PipDone`/`PipTodo`, with `NearDone` gold at 75 %+. They replace the vignette fill and the bar.
  Above ~40 bits the pips are under 3 px each, so fall back to a plain 4 px bar at that point. Spiritual
  Childcare's 38 is the known worst case in my list and still renders as pips.
- **Guidance badge:** `BodyFont` in the tier colour, right of the pips, with the same tooltip and peek
  click as today (`GuidanceInfo.Describe()`, `HuntService.Peek`, pack-backed tiers only).
- **Hide affordance (Here only):** an `x`/`+` glyph at the top right of the title row, 16 px, with the same
  `ContextMenuStrip` (Not today / Not interested / Unhide). A hidden card is dimmed to opacity 0.55. The
  behaviour is unchanged from Phase 31.
- **Target toggle:** the eye, 22 px, far right of the third row, with the same
  `track_enabled/disabled.png`, and `Checked` synced on `AchievementUntracked`. Clicking the card targets
  or drops it, with the 15-cap notification.
- **Badges (1.1.0):** up to three of 16 px with 4 px between them, centered under the icon at y 68. Nothing else is there, so they take no room
  from the title, place, numerals or switches at any width; three are as wide as the icon. See "Badges and their filter" in §9.
- **Tooltip:** the remaining items (`AchievementProgress.RemainingText`) on the whole card, as today.
- **Background:** `CardBackground` fill, `CardBackgroundHover` on hover, and the `Complete` tint when
  complete. It's one `Control` that paints itself and owns at most nine child controls (guidance label,
  hide label, two route switches, two eyes, three badges).

Must keep (verified 2026-09-12 against the then-current `AchievementListItem.cs`, which became
`AchievementCard.cs` in Phase 40; unchanged from PLAN's list): track/untrack on click and the 15-cap
notification; `AchievementUntracked` sync; the badge with tier colour, tooltip and peek click; near-done
gold at 75 %+; the remaining-items tooltip; the complete state; the category icon; and the Phase 31 hide
affordance and context menu, with its `Dispose` in `Unload` (the `ContextMenuStrip` reparents itself to
`SpriteScreen`).

Columns: `CardLayout.MinCardWidth` goes from 360 to 380. That gives two columns from ~770 px usable, which
the 900 px minimum window always has, and one column below that if Phase 42's resize ever allows it.
Three columns was direction A's trade, and it lost along with A. The place row needs the width.

## 4. The window body — `WindowBodyPainter` (Phase 41)

We draw our own frame, but only the part that's broken. `TabbedWindow2` stays: tabs, sidebar, drag,
close, emblem, title text and `SavesPosition` are all native-size textures, and they're the GW2 look. The
stretched background goes.

*Verified against Blish v1.3.0:* `WindowBase2.PaintBeforeChildren` calls, in order, the private
`PaintWindowBackground` (the stretch), `PaintSideBar` and `PaintTitleBar`. `TabbedWindow2` doesn't
override `PaintBeforeChildren`, only `PaintAfterChildren`, for the tabs. `ContentService.Textures.
TransparentPixel` exists. So:

1. Build the window with a transparent background texture, sized to the frame we want the padding maths
   done for: a bundled `ref/window_blank.png` at, say, 1000×760 with the content rect we choose.
   `ConstructWindow` only reads its dimensions, so the stretched draw is now invisible.
2. Override `PaintBeforeChildren`. Paint the body first, then call `base.PaintBeforeChildren(...)` so the
   native sidebar fade and title bar land on top.
3. Paint the body in a shared `UserInterface/WindowBodyPainter` that both windows use:
   - a `WindowBody` flat fill over `bounds` below the title bar (the Hero panel's content area is a flat
     dark translucent, with no texture there either);
   - a 1 px `CardBorder` line around the body, and a 1 px lighter line under the title bar;
   - Blish's own `fade-down-46` (`GameService.Content.GetTexture("fade-down-46")`) as a 46 px gradient
     under the title bar. The sidebar already uses it, so the move from the native title bar to our body
     reads as one piece;
   - the existing `605025` left-side accent (already in `ref/`) at native size along the content's left
     edge, on the overview window only, so it still reads as a GW2 panel rather than a flat box.

   Nothing in the body scales with the window; it fills. That's the whole fix.
4. `AchievementTrackWindow` (`WindowBase2`) does the same, with its `background.png` replaced by the
   blank. `ApplyWindowFrame`'s comment about `ConstructWindow` painting at native 350×600 no longer
   applies, but keep its rule to set `Size` and not re-run `ConstructWindow`. That part still holds.

Not doing: a 9-slice from game window-edge assets. The asset ids aren't verified, the Hero panel doesn't
visibly use ornate edges on its content area, and a flat body is what my own BACKLOG note asked for.

---

## 5. Size to content and live resize (Phase 42 — was Phase 40)

The brief is unchanged: `CardGrid.ContentHeight` sizes the overview window to its content, up to the
screen clamp, and `CanResize = true` with the size persisted in `Storage`. Two notes from the redesign:

- With 92 px cards in two columns, ten cards are 5 rows, ≈ 500 px. That's still under the 640 px body, so
  a short window on a short list will finally be visible on a two- or four-card map.
- The BACKLOG resize mystery (children not reflowing on horizontal drag) only ever affected `FlowPanel`
  children. `CardGrid` re-lays out in `RecalculateLayout`, which `OnResized` triggers. If horizontal drag
  still doesn't reflow the grid, run the empirical bisect BACKLOG asks for, and ship the phase without
  `CanResize` rather than with a handle that doesn't work.

---

## 6. The Target List (Phase 43) — the compact window is the window

*Window body and height (0.12.8).* Both windows sit on the main window's panel texture (asset 155985) by default; the
settings "Target List background" and "Inspector background" switch each to the flat black body (Textured / Black), live.
The regions are the same either way, so nothing moves. "Target List height" and "Inspector height" are Fit to content
(default) or Fixed. Fit sets the window height to the content (rows, Here strip and session line; the Inspector's
stacked content) plus the frame read off the window (Size.Y minus ContentRegion.Height), at least a minimum and at most
85% of the screen height, then the content scrolls; the width stays the user's, the top edge stays put unless the window
would run off the screen bottom. The Target List stops growing at 15 rows (0.25.0), or at the maximum the player sets by
dragging the resize corner; it's kept in rows, and a double-click on the corner puts it back to 15. Fit never writes the window's own height as
the saved one: the placement keeps the last Fixed height for when Fixed is chosen again. The maths is `WindowFit`
(unit-tested). Height-fit idea adapted from Quarry PR #8 (Matsadura, MIT).

*Window titles (0.12.6).* Blish's own title is a fixed 32 px, so the Target List and the Inspector leave it blank and
draw their own (`WindowChrome.DrawTitle`) at the window's text size + 4 px (Small 16, Medium 18, Large 20, ExtraLarge
22; bold), trimmed with an ellipsis to the room left of the title-bar buttons. Both windows have the same overlay mode
(`WindowChrome`): no body, only an optional backdrop whose opacity is the window's overlay-opacity setting; the title,
emblem, ◐ and close button stay, so the window can still be dragged and closed.

*Opening the two (0.12.9).* The Wisp window's title bar has two 24 px painted, hit-tested buttons left of the close button
(`WindowChrome.TargetListButtonRect` / `InspectorButtonRect`): the eye (Target List) and an "i" (Inspector), with tooltips.
The corner icon's right-click menu (`Control.Menu`) has Open Wisp, Target List and Inspector. They replace the "Target List"
buttons that sat in the All achievements and Here tabs. "Open" is `IInspectorWindowManager.ToggleDefault`.

*Always openable (0.12.10).* The Inspector opens with nothing selected: the menu item and the title button are always
enabled, and the body is a plain placeholder ("Select a target in the Target List to see its details here."). With
something shown, a Clear button returns it to the placeholder (0.12.12: a painted eraser icon in the title bar, left of the overlay glyph; tooltip "Clear: stop showing this item"; `WindowChrome.InspectorClearRect`). The default Inspector also drops what it
shows when that achievement is untracked (dropped, or finished and auto-untracked; `InspectorSelection`); a pinned copy
keeps what it shows, since pinning is asking for that.

*Fit and trim (0.12.10).* Fit-to-content adds a small safety margin (`WindowFit.SafetyMargin`), re-fits on the next
frames after any content change until the measurements settle, and turns the list's scroll bar on only when the content
is taller than the screen cap allows, so it no longer flashes. Names are trimmed from their full text against the width
the row really has (`RowLayout`): the progress column is as wide as its text, and a resize or text size change trims
again.

I decided on 2026-09-13, replacing the 09-12 plan to keep both modes: the minimal Target List plus the
Inspector (§7) replaces both modes of the Tracked window. Full mode's per-achievement panels were the only
place to read notes and tick objectives without a pop-out. The Inspector is now that place, so the panels,
the compact/full toggle, "Collapse All" and "Close all Subpages" all go. Every feature survives in one of
the two places.

```
┌ Target List ──────────────────────────────────── ✕ ┐  300 wide (Storage.TrackWindowCompactWidth), native title bar
│ Lost Lore                          8 / 11   👁     │  40 px row, line 1: name · x/y · drop
│   ↗ Lost Lore record                  172 m  (wisp)│           line 2: bearing · nearest objective · distance · guide icon
│ Character Growth                  11 / 16   👁     │
│   ↘ Character Growth                  150 m  (wisp)│
│ …                                                  │
│               Done this session: 2                 │  18 px, TextMuted
└────────────────────────────────────────────────────┘
```

- **Body:** §4's painter, with `background.png` dropped. The title bar, emblem (the eye) and close button
  are native.
- **Rows, 40 px** (were 24). Line one is the name (`BodyFont`, `TextPrimary`, ellipsised), with `x / y`
  right-aligned (`NearDone` gold at 75 %+) and the drop (untrack) eye at 14 px. Line two is the nearest
  remaining objective (`TextSecondary`, truncated, with the full text and the remaining list in the
  tooltip), a relative bearing arrow, and the distance in Bold `TextPrimary`. A row with no placeable
  objective shows `no route on this map` in `Rank` colour as line two, with no arrow.
  `ApplyNearestToRow` already exists in `AchievementTrackWindow.cs`, so the row shape is catching up with
  the plumbing. The 3 px bar is gone, and the numerals carry progress.
- **Bearing arrow:** the objective's direction relative to where the camera looks, drawn as one small
  stroked arrow that rotates freely (never emoji) and is redrawn every frame (0.9.1; the earlier eight-way
  snap was dropped as jittery). Arrows are on the Target List only (guide heading and rows). The Here cards
  carry none (0.10.0) and the Inspector none (0.15.0).
- **Guide icon (0.10.0):** at the right of line two, a small `wisp_icon.png` (the wisp in colour). Click it
  and the in-world wisp (below) leads to that item's nearest remaining objective; click another row's to
  switch, the same one to stop. In colour while active, dimmed otherwise. Hidden for a locked item, for an
  area objective (no spot to lead to) and for a parent whose line is a hint.
- **In-world wisp (0.10.0, rigid offset 0.11.1):** camera-facing quads in Blish's world (`WispGuideEntity`,
  drawn with `AlphaTestEffect` through `GameService.Graphics.World.AddEntity`). Since 0.17.5 it shows only with live
  positions (`LiveCamera`: BhudLens passes RTAPI's into Blish); after 2 s without them the 2D wisp takes over, and a note
  under the style setting's status dots says why (0.32.0: from the next time the page is opened, see "Only the options of the wisp in
  use"). Each frame it is the live character position plus an offset: along the ground bearing toward the target (how far: next point) and 3 m up (4 m while
  `CurrentMount` is not `None`), plus the 0.10.0 bob, unchanged, plus the trailing
  (0.18.4, `TrailSpring`, setting **3D wisp trailing**): speeding up or turning leaves the wisp behind, up to 5 m along the ground and
  2.5 m in height, and it eases back; running steadily straight ahead and slowing down add nothing. It fades out over
  the target. Another target (0.19.4, `TargetGlide`) swings the wisp around the player to its new spot in 0.9 to 1.9 s, gathering speed
  and then settling. No follower, prediction or anchor
  (0.10.0 followed, 0.10.1 extrapolated, 0.11.0 hopped between anchors; all were rejected in game), so it moves
  as smoothly as the player. Within 8 m of the target (10 m on a mount; the lead distance doesn't count since 0.26.0, and never goes past the target) it blends by distance (smoothstep)
  into the hover point, 1.2 m over a known-height target or 4 m above the player otherwise; the blend is
  continuous. Within 0.5 m of the target the last bearing is held. The quad is 0.5 m wide up close and grows
  with distance (1x within 3.5 m, at most 3x), about 0.7 m at 5 m. The bearing is plain ground geometry,
  the same direction `DirectionMath` gives the arrow. While BhudLens captures the 3D layer, **Draw 3D wisp** picks
  the UI layer (`WispOverlayControl`, the default) or BhudLens's 3D layer behind the game's UI (`ShiftDepth`); the log says
  which. The setting "Wisp guides to nearest tracked
  objective" (on by default) does the same for the nearest remaining objective across every tracked,
  unlocked item; a row icon wins while active. The entity exists only while guiding.
- **How far ahead (0.26.0; 5 m all round before):** two settings, `GuideMath.Ahead`. **3D wisp distance in front** (3 to 20 m, default
  8) counts with the target where the camera looks, **3D wisp distance behind** (1 to 10 m, default 3) with it right behind. Turning the
  camera takes the wisp round on an ellipse that bends around the player's back like a circle, so the sides are in between (3.6 m at the
  defaults); 1.4 times that on a mount. Tried in game before it: moving in within 90 degrees (0.26.1, a slide along a straight line) and
  a wider ellipse with the player in a focus (0.26.2, flat across the back, too far out at the sides). With the camera nearly straight down it eases to the distance at the sides. Under 5 m the trailing
  is scaled down along with it, so the wisp can't fall through the player. Mounting and dismounting glide (`TargetGlide`). Chosen by the operator over pulling the wisp in
  automatically to keep it on screen.
- **The wisp's look (0.19.4):** `WispArt` stacks three pictures, back to front: the halo, the flame and the light on top. The
  flame is a 128-frame loop at 44 frames a second without a seam (`ref/wisp_flame.png`, 16 x 8 frames of 192 px). The halo and the light follow `WispAnimation`'s random swell, so the whole
  never looks like a loop. The colours are in the pictures, not tinted. Both wisps draw the same stack.
  `tools/wisp-art/make_wisp.py` draws the pictures, the corner icons, the window emblem, the
  Closest to Done tab's ring and `docs/images/logo.png`. The corner icon is the same drawing in light grey.
  **3D wisp size** (20 to 200, default 50) scales the 3D wisp, **2D wisp size** the 2D one.
- **Outside gameplay (0.18.4):** when Blish's `IsInGame` goes false (no position from the game for half a second: a cutscene,
  a loading screen, character select) the wisp, the Target List and the Inspector hide, also before the game has
  sent its first position (0.25.0; `GameplayRule`, `WindowHold`). The main window doesn't since 0.25.0:
  Blish has its own option for that. The log has a line for each change.
- **Nearest strip: removed in 0.10.0.** It used to show the closest objective across all targets. The
  waypoint-copy icon survives in the title bar and still copies the waypoint nearest that objective
  (`NearestObjectiveService.NearestWaypoint`), refreshed on the same accumulator as the Next lines.
- **Menu (`⋯`): removed in 1.0.0.** The rows had covered it, so it couldn't be clicked. Its Pathing buttons are in Settings, under Profiles.
- **Row click:** left-click a row and the Inspector shows that achievement (§7). Right-click a row for the
  same menu the Here card has, where it applies (Drop, Show route in Pathing). The Inspector's pin
  replaces the old "detach into own window".
- **Height:** rows × 40 + a 4 px gap + summary, from the row count, capped at the screen clamp. That's the
  `GetDefaultCompactHeight` shape with the new constants. Phase 36's toggle-derived height function
  replaces it later, and nothing here gets ahead of that. Width stays `Storage.TrackWindowCompactWidth`.
- **Storage:** `TrackWindowCompact` goes dead. Leave the field and stop reading it; Phase 44 deletes it.
- **Saved progress (0.27.0):** Wisp starts from last session's progress (`wisp/account_progress.json`) and swaps in the account's own
  when the API answers. Until then the session line's place says "Progress from your last session", with "Check API key." or "Can't
  reach the API." after it when that is why. `IAchievementService.HasProgress` is enough to show something; announcing, untracking and
  tracking what's unfinished need `ApiStatus` Ok, which only the account's own progress gives. A daily or weekly that has reset since
  the save (00:00 UTC; Monday 07:30 UTC) counts as not done. Whether one resets is saved with it, since the API's records aren't in yet
  at the start; one Wisp has never seen the record of counts as saved until that record comes in. The All tab builds its cards again when the
  account's own progress differs from what they were built from.
- **Another account (1.1.0):** every new API key from Blish is asked whose it is (one request). If it's another account's, the progress shown
  goes, `AccountSwitches` goes up and this account's own is fetched. What it had done before is a baseline: not announced, not untracked, and
  no reason to drop a hand tick (`ProgressOwner`, `HandTicks`). When the API won't say whose the key is but does give the progress, that
  progress is shown after the quick retries (10, 30, 60 s), handled as if it were another account's and not saved until the account is known;
  with no account known before, at once and as usual. The Target List, hides and hand ticks are shared by all accounts.
- **Session summary and empty-state label:** `BodyFont`, `TextMuted`. The empty state reads "No targets
  yet — open Wisp and target something."

---

## 7. The Inspector (Phase 45) — one detail pane, not N pop-outs

The Inspector replaces both `AchievementDetailsWindow` and `SubPageInformationWindow` as the default
detail surface. It's one fixed-size window, 320 x 490 px of content (since 0.12.4 on the main window's panel texture, with its position saved as screen fractions by `PlacementTracker`; text size follows the "Inspector text size" setting; since 0.12.6 the title is drawn by the window at body size + 4 and an overlay mode, the ◐ button and "Inspector overlay mode" / "Inspector overlay opacity (%)" settings work as on the Target List). Content taller than that scrolls. It shows whatever was clicked last, either a whole achievement or one objective,
and a new click replaces it. "Close all Subpages" disappears, because nothing accumulates. It isn't inline
expansion because a 300 px list can't hold a wiki image or three lines of notes and stay compact.

**Achievement view** (from a Target List row click, or the achievement name in the breadcrumb): the
achievement name (`NumeralFont` size, i.e. 18 Bold), the chips row, the description and requirements
(today's top-level text, through `FormattedLabel` with `BodyFont` as its base font), the Next line with
bearing, distance and waypoint copy, and the actions: *Show/Hide points* and *paths* (for every
achievement with a route in the packs, also with nothing left on this map, 0.33.3; they need Pathing, and Pack items
not set to Leave alone), *Copy waypoint* and *Wiki*.

**Objective view** (from a chip click): the breadcrumb `Lost Lore · objective 6 of 11` in `SectionFont`,
the objective name (18 Bold), the chips row with the selected chip ringed, the wiki image if the subpage
has one (`ExternalImageService`, scaled to width, never upscaled), the notes, the place line (sector,
bearing, distance and a waypoint-copy icon), the Ticked by you toggle with its API note, and the same
three actions.

**Chips** are the objective tiles, redrawn. They have three states, never shown by colour alone (the
Phase 26 rule):

- Confirmed by the API: solid `StepDone` green, can't be unticked. With a `StepTicked` bar of `IconStyle.StepBarHeight` (4 px) along the
  bottom once the player stopped the guiding to it (0.33.2), as long as what was dropped is in the packs. The API doesn't list the steps any more once the whole achievement is
  done, so then they're all green if it needs them all. Where it needs fewer, they stay gray and the tooltip says why (`StepProgress`).
- Ticked by you: solid `StepTicked` blue with a white number, can be reverted (0.33.1; the tint and Blish's panel border it had covered
  the number at this size).
- Not done: `PipTodo` fill, with the number in `TextSecondary`.

They're 24 px tall with a 3 px gap, and they wrap. The row-number text stays, because the Next line and
the remaining-objective prefixes refer to it. The numerals' tooltip says `N confirmed · M ticked by you`.

Reconcile: when the API later confirms a bit that was ticked by hand, drop the manual flag so the chip
goes solid. That change is the visible moment when the game catches up, which today's design can't show.
Before building, check whether `Storage`'s manual completion is per bit or per achievement (`Storage`
has `ManualCompletedAchievements`, and Phase 30 added manual-tick completion). If it's per achievement
only, a per-bit manual set in `Storage` and `AchievementProgress` has to land first.

**Navigation.** The chips row is the navigation, and it shows in both views. Click a chip to open the
objective view. Click the selected chip again, or the achievement name in the breadcrumb, to go back to
the achievement view. Click another chip and the selection moves straight to it. A Target List row click
always lands on the achievement view, never on a remembered objective. The selected chip has a 2 px
`NearDone` gold ring. That ring is the only "you are here" marker; the breadcrumb stays quiet.

**Click rules.** These replace any earlier "click to tick". Left-click always inspects. Ticking takes a
separate action: the Ticked by you toggle in the objective view, or a right-click on the chip, which does the same. Hovering a chip says
what a right-click does now.

Right-click (`StepProgress.RightClick`, 0.33.2), where "here" is an unlabelled trail or pin within 25 m that's still left:

| Chip | Something here | Nothing here |
|---|---|---|
| Not done | ticks it and drops what's here | ticks it |
| Ticked by you | unticks it and brings back what was dropped for it | the same |
| Confirmed | drops what's here; never brings back. Nothing while at something already dropped for this step: what else is there can be the way to an open one | nothing |
| No match in the API, or the achievement is done | nothing | nothing |

What's dropped is saved with the step (`DismissedPin.Step`) and counts while that step is done, ticked or confirmed: not after a reset, for
an account that hasn't done it, or once unticked. Until progress is loaded it counts. It's the closest trail and the
closest pin of each pack (`RouteAt.Here`): packs mark the same spots, and the wisp would lead back to the next one. The Undo button takes
back the last click, and is the only way back for a confirmed step. "Stop guiding to this trail / pin" uses the same list, without a step.

**What's left (0.33.2).** Unlabelled pack points (no step) have one rule, `UntaggedRule`, for the Next line, arrows, wisp, waypoint, cards
and Here. They're no longer left when:

- every step the wiki's table puts on this map is done (`StepPlaces`; only if the rows match the steps one to one and each has a public map),
- a pin is in an area whose steps are all done, or a whole connected trail touches such an area and none of an unfinished step (`StepAreas`),
- the player dropped them.

A trail is what the marker index calls one (`TrailPaths`): a file's sections in a row, as long as each starts within 20 m of where the last
one stopped. Packs cut one way into many sections. Distances to a trail, for what the player is at, go by the line between its points.

**Done on this map (0.34.0).** When nothing of a shown route is left on the map the player is on (`DoneOnMapRule`), `RoutePartsService`
hides its points and paths there, marker by marker. Since 0.35.0 the categories Wisp turned on go off in Pathing too, once all their maps are
done (PACK-ITEMS-DESIGN.md). Nothing left means nothing for the Next line or the wisp, so what the player stopped the guiding to counts as
done. Until the map's data and the order of the steps are in, it isn't done if the wiki places any of its steps, unless it was done when the
player was last there (0.35.0). It's worked out again about once a second and at every map change. Another shown route that still wants the
category keeps it. An achievement the API says is done isn't affected: Wisp has let go of its route by then.

There the Inspector's buttons and the Target List's menu say Show. For a route Wisp shows, a click only changes this map, until a step
opens, Blish closes or Target List per character swaps the list. There is no switch for the other maps: that's on a map with something left.
A part the route doesn't have on this map is still switched for all maps.
A route that isn't shown, or that the player turned off in Pathing, is switched on for all maps, as always. Hiding its last part on that map
again switches it off, unless it was switched for all maps or tracked since, or what was shown here is forgotten.

**Where to lead (0.33.2).** `RouteAt.PinsFirst`: for each step, and for the unlabelled points together, to the nearest pin. To a trail only
when no pin is left, since the wisp doesn't follow trails and would stop at the nearest bit of one. What counts as left doesn't change.

**Pin (dormant since 0.12.12).** The "Pin" label is off in the UI (`InspectorWindow.PinLabelEnabled`); the code below is kept, compiling and tested, until the BACKLOG review decides whether to delete it. With it off, selecting another target replaces what the single Inspector shows. Originally: a pin in the title bar (native `WindowBase2` chrome; the pin is a 16 px glyph left of the close
button). A pinned Inspector freezes its content, and the next click opens a fresh Inspector. This is
today's "detach into own window", kept as the exception rather than the default. Pinned copies close with
their own ✕. `InspectorWindowManager` keeps a `pinnedWindows` list for this (the old
`AchievementDetailsWindowManager` was deleted in Phase 53).

**Target List guide line and heading (0.12.13).** A row's second line (arrow, objective name, distance) is dropped when the objective only repeats the achievement name (trimmed, ignoring case, or has none): the arrow and distance then sit on the name's line after the name when they fit without trimming it (`GuideLineText.Decide` / `InlineFits`), else a second line holds just those; with both off a repeating row is one short line. "Show distance" hides the metre count (0.12.15: on the list rows only; the heading always shows it). "Show guide heading in the Target List" (Settings tab, Target List group; on) shows a strip (accent-blue tint, body font, arrow, name, distance, " (pinned)" when a row icon chose it) between the title bar and the list; `StripHeight` follows it, so the strip takes no space when hidden and Fit to content counts it. The row icon (`ResolveTarget` in `WispGuideService`): an active icon wins over "Guide to nearest" and stays until clicked again or the item is untracked; it does not fall back to nearest when the item has nothing to lead to. The Inspector's content inset was 3 px here; it is 1 px since 0.12.15 (`ContentVerticalInset`, now `WindowTopLayout.InspectorContentInset`).

**Target List rows and the title-bar gap (0.12.14).** "Target List row layout" (Settings tab, Target List group): Single line (the default until 0.19.7, now Two lines) is `[arrow slot][name][distance] ... [count][eye][wisp icon]` (`RowLayout.SingleLine`): one uniform row height (`OneLineRowHeight`, at least the 16 px icon plus 4 px above and below, so it stays tall enough at every text size; Blish scales the whole UI, so 4K needs no extra), the icon column and arrow slot reserved on every row (0.12.15 dropped the slot when the arrow was hidden; 0.12.16 reserves it again, `RowLayout.ArrowSlot`), the distance column as wide as the widest distance, the name taking the rest and trimmed from its full text on every layout pass (resize, text size). Two lines is `name` / `[arrow][objective · distance] ... [count][eye][wisp icon]` (`RowLayout.TwoLines`), the objective shown only when its name differs from the achievement's. Fit to content sums uniform row heights. The guide heading uses the body size + 2 px (`TextSize.HeadingPx`). The Target List and the Inspector use `WindowChrome.CompactBackgroundRegion`: the panel art with its top band cropped (41 px here, 45 px since 0.12.15; the main window uses it too since 0.12.15). The crop alone never moved the content: see "Content flush under the title bar (0.12.16)" below. The three Esc options are on the Settings tab (`WindowSettingKeys.Escape`).

**One Settings tab (0.12.15; split over three tabs in 0.12.12).** The Wisp window has a single Settings tab (0.12.15: sections under small headings; 0.12.16: a left menu, below) over the groups of `SettingGroups`, in order: Guide wisp (`GuideSettingKeys`), Target List and Inspector (`WindowSettingKeys`), General, Hunt & Esc. A key `SettingGroups` does not know falls under General. All are views over the one module `SettingCollection` (`SettingEntriesView`), which now follows the tab's size, shows a vertical scroll bar when the rows are taller than the tab, and rebuilds its rows after a resize settles.

**Reuse.** The two windows this replaces already render everything the Inspector needs
(`FormattedLabelHtmlService`, `ExternalImageService`, the `SubPageInformation` models, the objective
control factories). The Inspector is one control with two shapes over those, with no new rendering.

---

## 8. Naming (Phase 41 for window copy)

- **Module:** Wisp (manifest namespace `schmevn.wisp`).
- **Windows:** the overview window is titled Wisp, the tracked window is Target List, and the detail
  pane is Inspector.
- **Tabs:** *Here* (kept; it's the product's own word) and *All* for the category tree.
- **Verbs:** the header button is *Target these (N)*. The eye's (0.25.0: and the all-characters eyes', see
  `PROFILES-PAGE-DESIGN.md`) tooltips are *Target
  this* / *Drop this*. The Here card's menu keeps *Not today* / *Not interested* / *Unhide*.

---

## 9. What to look at during the load-test

Test at Small / 100 % DPI (my setting) over a bright map (Seitung harbour at noon) and a dark one. The bar
for "done" isn't "crisp as the game". It's this: every label is readable at arm's length, there are no
fuzzy halos, no stretched frame and no card taller than its content, and next to the Hero panel ours no
longer looks a decade older. New this round: you can tell from the Target List alone what to walk toward
and how far it is, without opening anything.

A reference to study, not copy: *Regions of Tyria* (my example, BACKLOG 2026-09-09), for text that sits
inside the game's visual language.

**No crop, clean left edge (0.15.4).** The top crop described in the next two notes is gone: Blish draws the art from the window
region without clipping it, so the 45 px crop pushed the art out above the title bar, and the content was moved up by
`WindowTopLayout` anyway. All three windows use `PanelRegions.Background` again. The Wisp window also trims the art at its
left edge (`PanelRegions.ClipLeft`, `AchievementOverviewWindow.PaintBeforeChildren`), because asset 155985 is rough there.
Pathing ships its own trimmed copy of 156006 (`ref/png/controls/156006.png`), solid from column 33 to 35 on every row; the
game's 156006 is as rough as ours. Two side effects of the full region: `Padding.Top` goes from 31 to 11, so the selected tab
(`TabbedWindow2` samples the art at `y - Padding.Top`) is 0 to 21 texture px off the art behind it at the default 913 x 691, first tab to fifth, instead of 65 to 78; and
Blish's double-click reset on the resize corner (`WindowRegion.Height + 40`) gives 731 px instead of 686.

**Tighter top (0.12.15).** The top space is the 40 px Blish title bar (fixed) plus what we add under it, so only the latter is cut: `PanelRegions.CompactTopPad` 4 to 0 (the crop is now 45 px), the main Wisp window uses the same `WindowChrome.CompactBackgroundRegion` (it kept the full 45 px band before), the Inspector's `ContentVerticalInset` 3 to 1, the Target List's empty `StripHeight` 2 to 0 (heading strip: 1 px above, 3 below), and the Settings list's top padding 6 to 2 (`SettingEntriesView.TopPadding`). Title-bar buttons are painted and hit-tested at window level, unchanged. New Target List switches "Show arrow on list items" and "Show distance on list items" (`ShowDistance`, relabelled) apply to rows only; the guide heading keeps its arrow (still subject to "Show direction arrows") and distance; hidden columns reserve no space (0.12.16: the arrow slot is reserved again so names keep a fixed indent; the distance column still collapses).

**Content flush under the title bar (0.12.16).** The band the 0.12.14 and 0.12.15 crops did not close came from Blish itself
(1.0.0 `WindowBase2.ConstructWindow`, decompiled): it sets `Padding.Top = max(windowRegion.Top - 40, 11)` and
`ContentRegion.Y = contentRegion.Y + 40 - Padding.Top`, so with the cropped region (top 71, content top 71) the content
started at y 80, 40 px under the 40 px title bar, and every pixel cropped off the art's top came back as padding. The art
itself is drawn with its content edge at y 40. Each window (Wisp, Target List, Inspector) now sets its `ContentRegion.Y` to
`WindowTopLayout.ContentTop` (title bar 40 + `ContentTopPad` 2 = 42) right after construction, keeping the bottom edge;
`WindowBase2.OnResized` keeps X and Y and only recomputes the size, so it stays. First content row, in window pixels: Target
List 43 with the guide heading (strip at 1 px), 42 without; Inspector 43 (1 px inset); Wisp window 42 (tab views start at the
content top). `WindowTopLayoutTests` computes these with Blish's formulas and checks the art's content edge stays at y 40 at
every height. The Target List's three title-bar icon holders (painted and hit-tested by the window) are parked off the window,
since Blish hit-tests children outside the clipped content area and they would otherwise cover the painted icons; the window
shows their tooltips itself.

**Settings menu (0.12.16).** The Settings tab is laid out like Blish's own Settings window: a "Settings" panel on the left with
a Blish `Menu` of the six groups (Guide wisp, Target List, Inspector, General, Hunt & Esc and, since 0.21.0, Profiles; icons from the module's own
textures and the cog/map assets), and a scrolling page on the right with only the selected group's settings
(`SettingGroups.KeysIn`; every key is on exactly one page). The menu is a quarter of the tab, 120 to 220 px
(`SettingGroups.MenuWidth`). The group picked last is remembered for the session.

**Only the options of the wisp in use (0.32.0; one set since 0.32.1).** The Guide wisp page shows the 3D options with World and live
positions, and the 2D ones with Screen or with World but no live positions, when the 2D wisp stands in; never both (`GuideOptions`, lists
in `GuideSettingKeys`). The style, the status dots and the shared settings always show, and hidden settings keep their values. Live
positions come and go, so the page is only decided when it's opened (the tab, the group or the window) and when the style changes. In
between no row comes, goes or moves. A drop under 2 s doesn't count (`LiveHold`, the same answer the wisp itself uses). The note under
the dots says why the 2D options show under World. Its room follows the same moments; if live positions come on while the page is open,
its text says to open the page again for the 3D options. After a drop on an open page only the dots and their tooltips say so. All rows
are built and the others hidden, so the page isn't rebuilt: the scroll position and the focus stay (Blish's scroll bar goes to the top
when the height changes; the view puts it back).

**Padding like Blish's own windows (0.12.17).** After 0.12.16 in game ("add back just a little padding at the top") and a
screenshot of Blish's own Settings window, whose menu sits about 21-24 logical px from both the title bar and the sidebar:
one constant, `WindowTopLayout.ContentInset` = 20, is the top inset of all three windows (`ContentTop` 60) and the Wisp
window's left inset from its tab sidebar (sidebar ends at x 47, content at 67; was 60). The bottom edge and the fit maths
are unchanged (Fit reads the frame off the live content region). First content row: Target List 61 with the guide heading,
60 without; Inspector 61; Wisp window 60. The sides come from the content rectangle passed to `ConstructWindow`
(`WindowTopLayout.ContentRect(left, right)`): Blish sets `ContentRegion.X = content.X - windowRegion.X` and keeps
`windowRegion.Right - content.Right` as the right margin through every resize, and draws the art from the window region
alone, so the art does not change. The operator then asked for half the side padding on the Target List and the Inspector:
Target List content region 30/44 to 15/14 px (rows, with their 16 px scroll reserve, 30/60 to 15/30 px from the edges;
heading strip 32/46 to 17/16); Inspector 30/44 to 10/20 px (text, with its 10 px pad and 14 px scroll allowance, 40/48 to
20/24 px), its content still 320 px wide so the window is 44 px narrower. The Wisp window's right margin stays 44 px.
`WindowTopLayoutTests` checks all of these. "Show direction arrows" moved from the Guide wisp group to the first item of the
Target List group (same key and value), relabelled "(guide heading, list, Inspector)" since it is the master switch for all
three.

**Wisp window padding and the two-column grid (0.12.18).** After 0.12.17 in game ("too much padding"; "Closest to done" in
one column): the Wisp window's own inset, `WindowTopLayout.WispContentInset` = 13, is both its gap from the tab sidebar
(content at x 60, the 0.12.16 rectangle 100, 71, 809, 605) and its top (`WispContentTop` 53). The Target List and the
Inspector keep `ContentInset` = 20 at the top and their halved sides. The column loss: a bordered `CardGrid` needs 796 px
for two 380 px cards (`CardColumns`: 4 + 4 border, 12 scroll allowance, 8 gutter); at the 900 px minimum width 0.12.17's
inset of 67 left 789. `CardColumnsTests` checks two columns at 900, 913 and 1200. The Story tab re-lays its header,
toolbar and rows when the window resizes (it kept the width it was built at). The Here tab's no-category line says when
no path pack is installed (`IMarkerPackIndexService.HasPacks`, `HereStatusText`).

**Heading boxes, tab tooltips, 65 px left (0.12.19).** The Wisp window's content moves to 65 px from its left edge
(`WispSideInset` 18 off the sidebar; rectangle 105, 71, 804, 605); the top stays 13 and the right 44. At the old 900 px
minimum that leaves a 791 px grid, 763 usable, 5 px short of the 768 two cards need, so the minimum width is now 905
(`WindowTopLayout.WispMinWindowWidth`; `CardColumnsTests` checks it is the smallest with two columns). Each tab opens with
`HeadingBar` (`HeadingBarLayout`: a 40 px band of `(238, 233, 217) * 0.08`, title 10 px in, a 1 px `Black * 0.55` line,
bodies from y 44), after the header of Blish's own module settings page. Story and Here put their status label in it with
their buttons over its right end; All achievements and Settings show the tab name and drop their menu panels' titles. Tab
tooltips: Blish 1.0.0's `Tab` has no tooltip and `TabbedWindow2` shows the hovered tab's `Name` as one, so each `Name` is
`MainWindowTabs.Tooltip`: the tab name, then one sentence.

**Title-bar heading boxes, 62 px left (0.12.20).** Operator: the heading box should be "the same box that is used for the
title bar on the Target List and Inspector". `HeadingBar` now paints Blish's own title-bar textures (`titlebar-inactive`
and `window-topright`, from `GameService.Content.GetTexture`), cut as Blish 1.0.0's `WindowBase2` cuts them for a window's
40 px title bar: drawn from y -11, the left piece from x -2 up to 2 px short of the right cap, the right cap 16 px past the
edge (`HeadingBarLayout.TitleArt`, which works on the textures' run-time sizes and stretches the left piece if a band is
ever wider than it). Same 40 px height, title inset, button centring and body offsets as 0.12.19; the translucent band
and the line are no longer drawn. The Wisp window's content moves to 62 px from its left edge (`WispSideInset` 15;
rectangle 102, 71, 807, 605); at 900 px that is a 794 px grid, 766 usable, 2 px short, so the minimum width is 902.

**One heading box (0.12.21).** Operator, after 0.12.20 in game: "it looks like the previous box was left in place as
well", then: the ragged edges and the bit at the far right are the art and stay; the extra box is "the darker area on the
left and the hard end near the right". `titlebar-inactive` (1024 x 64) is dark on the left and fades out over its right
third; 0.12.20 cut it off where the cap starts, as `WindowBase2` does, which at a tab's width ends it while still dark.
`HeadingBarLayout.TitleArt` now scales it whole into the space left of the `window-topright` cap, with no seam, so it
fades into the cap.

**Support (0.30.2; a sixth tab in 0.30.0 and 0.30.1).** The last item of the Settings menu (`SettingGroups.MenuItems`), with the
speech bubble the tab had (`tools/make_support_icon.py`; 0.30.2 and 0.31.0 had none). Its page has no settings, only `ReportForm` (since 0.31.0 with the usage stats, `UsagePanel`, above it): labels 160 px wide with the boxes
next to them, at most 620 px. The boxes (`WrappingTextBox`) wrap and grow with their text, since Blish's neither wraps nor scrolls. The words are in `SupportText`; the design is in `docs/DIAGNOSTICS-DESIGN.md`.

**Help, and route icons with one meaning (0.33.0).** Too much was only in tooltips, and the route icons took the guidance color when off,
which looked like a third state. Now:

- **Route icons** (`RoutePartButton`): off is `UiStyle.RouteOff`, one gray for every tier (about 4.5:1 on the card), lighter on hover; on
  is `RouteShowing` in a lit box, as before. So on and off differ in brightness and shape, not only in color. The tooltip says what the
  markers do when a step is done (`GuidanceInfo.DescribeMarkers`) and names no color. The line on top of the card keeps the guidance color.
- **The "?"** is a painted, hit-tested title-bar button like the others (`TitleBarLayout`), with a tooltip. Wisp: 24 px at right edge -134, left
  of the eye; what it opens goes with the tab, and the Settings tab has none. Target List: 20 px at -128. The waypoint icon, which only shows
  at times, moved from -130 to -148, and the title gives way: "Targets" when "Target List" doesn't fit, as at the default 300 px. Inspector: 20 px
  at -120, left of Clear, inside the title reserve it already had.
- **The window** (`HelpWindow`): one for all. The same "?" closes it, another one switches it, Esc closes it. It opens beside the window it's
  about, never scrolls (at most 680 px, the smallest Wisp window) and remembers nothing.
- **The words** are all in `HelpText`, one page per window (cards, Story, Target List, Inspector), compiled into the tests. Files, sizes and colors
  come from `IconStyle` and `GuidanceStyle`, which the windows use too, and the marks are drawn by the same code. Add an icon file to
  `IconStyle` and the tests fail until a page explains it, or the test lists it as explaining itself (the lock, Open Wisp, Clear).
- **What goes in:** only what a player would get wrong or never find: colors, right-clicks, double-clicks, what "on record" means. Not what
  they expect or can see, and no samples of a state that's off by default (arrows on rows, the Here section in the Target List). A line has to
  be true in every state, so check it against the code; if the truth doesn't fit on one line, say less. Words are direct and technical.

**Badges and their filter (1.1.0, issue #165).** What an achievement gives, where a player decides what to do next:

- **Three badges** (`Badges`): mastery point, title, item to keep. To keep: a weapon, armor, a back item, a mini, or something that unlocks a
  skin. Not containers, trinkets or food. One tooltip line each: "Mastery point: Heart of Thorns", "Title: Golden", "Item: Mini Llama".
- **Pictures** (`BadgePicture`, the one place to change them): the game's own, by asset id through Blish, so nothing of the game's is in the
  repo. A mastery point has its region's sun, a title the crown (605001) and an item the small chest (605005), as in the game's achievement
  panel. Blish only loads ids in its own index. It has none for the points of Central Tyria, Heart of Thorns and Visions of Eternity, so those
  are another region's sun in their own color, with a little of the white one over it: a tint alone is darker than the game's.
  While a picture loads, or when it can't be had, `BadgePainter` draws our star, crown or sword in its place (`tools/make_badge_icons.py`).
- **Shared mastery points:** 25 achievements share 7 points, like the races' stories. The account gets a point once, so when one of them is
  done, the others lose the badge and no longer match the filter, as in the game (only its own "done" counts, not steps ticked by hand). One that's done keeps its badge, and without progress all
  have it. The file has the point's id (`point`) for these only. `AchievementBadges.Changed` is raised only when that changes something.
- **On the card** under the icon (§3). **In the Inspector** at the right end of the name's first line, in the Inspector's text size; the name wraps
  before them.
- **Where it's from:** `ref/achievement_badges.json`, made by `tools/make_badges.py`, so they're there at once and the filter knows all of them.
  Only an achievement newer than the file is looked up in the API, in the cards' own batches (`AchievementBadges`).
- **The filter** (`BadgeFilterDropdown`, `BadgeFilterRule`): Everything, Mastery point, Title, Item to keep. Each tab has its own, kept while Wisp
  runs (`BadgeFilterChoice`, whose `Picked` every pick goes through).
- **All achievements:** left of the sort order. The list keeps the categories with a match still to do and says how many; without the account's
  progress every match counts. A category shows its matches, finished ones too. It's worked out and made on a pool thread, and only put up on the
  main thread; while the same categories stay, only the numbers change. A new list keeps
  the groups the player had open or closed, and its place (`CategoryListPlace`). Never a list of all matches at once: there are 909 mastery points.
- **Here:** on a row of its own under the heading. It filters before the cap, so there are as many cards as without it if the map has
  them, and an empty list says what it was looking for, and "hidden here" counts only matches. It isn't there with "Show hidden" on. The Here part of the Target List and the note on a
  map change don't follow it.
