# Design system

The UI aims to feel calm, precise and physical. This file is the spec: tokens, spacing, type and motion. All values live in [`src/styles/tokens.css`](src/styles/tokens.css) and [`src/lib/motion.ts`](src/lib/motion.ts).

## What it avoids, and what it does instead

| Template tell | Instead |
|---|---|
| Pure `#fff` page with `#000` text | Warm off-white canvas `#F3F3F1`, near-black label `#1C1C1E`; dark mode on `#0E0E10` with elevation by lightness |
| Borders around every box | Depth from a 0.5px hairline plus two soft shadow stops; inputs are tinted fills with no border |
| Cards nested inside cards | One card per task (Request, Load). Sections inside are separated by space, not boxes |
| Everything shouting at once | One dominant element per screen: the **Start test** button in the editor, the **live req/s** number on a run |
| Rainbow charts with a legend box | One accent hue for the main series; amber only for the p99 tail; dashed neutral for the target |
| Axes that mix units (`750`, `1.5 s`) | One unit per axis: every latency tick switches to seconds once the axis reaches 1 s |
| A cliff at the end of every chart | The final partial second is left out of charts (totals still count it) |
| `transition: all 0.3s ease-in-out` | Interruptible springs with stated damping ratios (below) |
| Generic spinners for everything | Nothing for waits under ~300ms; a spinner only inside the button that's working |
| Modal confirm dialogs | Inline acknowledgement for external targets; errors shown next to their field |
| Tiny click targets | Every control is 44px tall, or 32px visually with an invisible 44px hit area |
| Colors that only mean something to sighted users | Status always pairs color with a label or an icon |

## Color

| Token | Light | Dark | Use |
|---|---|---|---|
| `--canvas` | `#F3F3F1` | `#0E0E10` | Page |
| `--surface` | `#FCFCFB` | `#18181B` | Cards |
| `--fill` | `#EBEBE8` | `#232327` | Inputs, segmented track, secondary buttons |
| `--label` | `#1C1C1E` (15.6:1) | `#F2F2F4` (16.9:1) | Primary text |
| `--label-2` | `#5C5C61` (6.3:1) | `#A3A3AA` (7.6:1) | Secondary text |
| `--label-3` | `#8A8A8F` | `#6C6C74` | Placeholders and axis ticks only |
| `--hairline` | `rgb(0 0 0 / .07)` | `rgb(255 255 255 / .07)` | 0.5px separators and card edges |
| `--accent` | `#0064D2` (5.4:1) | `#4D94FF` (6.2:1) | Primary actions, p50, focus |
| `--positive` / `--warning` / `--negative` | `#1D7F46` / `#A35400` / `#C62828` | `#45C27A` / `#E8A03C` / `#FF6B6B` | Status (always with a label) |
| `--chart-2` / `--chart-3` | `#5B57D9` / `#B8610A` | `#8C89FF` / `#F0A54A` | p95 / p99 |

Text contrast is AA or better everywhere, and primary text is AAA. Translucent bars, popovers and sheets use `saturate(180%) blur(24px)` over a 70% surface.

**Shadows (light mode):**
- Card: `0 0 0 .5px hairline, 0 1px 2px rgb(0 0 0/.04), 0 8px 24px -12px rgb(0 0 0/.08)`
- Raised (popover or sheet): `0 0 0 .5px hairline-strong, 0 2px 4px rgb(0 0 0/.04), 0 16px 40px -12px rgb(0 0 0/.16)`

In dark mode, shadows become a 0.5px inset top highlight plus a hairline edge.

## Type

System font stack: SF Pro Text and SF Pro Display on Apple platforms, Inter or `system-ui` elsewhere. The browser handles optical sizing (`font-optical-sizing: auto`). All numbers use tabular figures.

| Role | Size / line height | Tracking | Weight |
|---|---|---|---|
| Hero metric | 64 / 64 (48 / 52 on mobile) | −0.045em | 700 |
| Large title | 32 / 36 | −0.028em | 700 |
| Title | 22 / 28 | −0.022em | 700 |
| Headline | 17 / 24 | −0.016em | 590 |
| Body | 15 / 22 (16 on mobile, so iOS doesn't zoom into inputs) | −0.009em | 400 |
| Footnote | 13 / 18 | −0.003em | 400–510 |
| Section label | 11 / 16, UPPERCASE | **+0.06em** | 600 |

Large text is tracked tight and small uppercase labels are tracked loose.

## Space and shape

- **Grid:** 4, 8, 12, 16, 20, 24, 32, 40, 48, 64, 96px. Nothing is off-grid.
- **Content width:** 1080px. Page padding is 32px (16px on mobile). The page starts 64px below the bar.
- **Card:** 32px padding (20px on mobile), 24px gap between cards, 20px from a section label to its content.
- **Radii are concentric:** card 24 → controls 12 → segmented track 10 → thumb 8 (track minus its 2px padding). Sheets use 24 and sit 8px inside the window edge.
- **Controls:** 44px tall; small buttons are 32px with a padded 44px hit area; Start test is 48px.

## Motion

Every animation uses a spring, so it can be interrupted and redirected mid-flight from its current position and velocity. Damping ratio ζ = damping / (2·√(stiffness·mass)).

| Name | Stiffness / damping / mass | ζ | Settles | Used for |
|---|---|---|---|---|
| `press` | 760 / 44 / 0.9 | 0.84 | ~140ms | Button scale to 0.97 on pointer-down, back on release |
| `snappy` | 520 / 40 / 1 | 0.88 | ~220ms | Segmented thumb, switch, errors, popovers, tooltip |
| `smooth` | 320 / 34 / 1 | 0.95 | ~300ms | Panels, sheet, preview reveal, page change |
| `exact` | 300 / 35 / 1 | 1.0 | ~300ms | Counting numbers and progress bars (never overshoots the true value) |

- **Press:** feedback is immediate on pointer-down; the action commits on release, so dragging off cancels it.
- **Sheet:** follows the pointer 1:1. It dismisses on a flick faster than 500px/s or a drag past 40% of its width; otherwise it springs back. It resists dragging left (4% elasticity).
- **Errors:** a 320ms horizontal shake (−6, 5, −3, 2, 0px), plus an icon and text.
- **Reduced motion:** `MotionConfig reducedMotion="user"` turns movement into instant changes; the looping pulses slow down.
- **Exits** are faster than entrances (80–150ms), so the next view isn't kept waiting.
