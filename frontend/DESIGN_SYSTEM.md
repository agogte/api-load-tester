# Design system

The UI is a stack of full-width sections with large, quiet type and one accent color. This file is the spec. The values live in [`src/styles/tokens.css`](src/styles/tokens.css) and [`src/lib/motion.ts`](src/lib/motion.ts); components use tokens, not raw colors.

## Principles

- **The color change is the divider.** Sections alternate white, light gray and near-black, edge to edge, with no gaps or rounded corners between them.
- **One accent.** Blue marks anything interactive, plus the main chart line.
- **Color means trouble.** Red and amber are the only exception to the single accent, and only for failures and warnings. Success is neutral. Status always comes with a label or a shape as well.
- **One dominant element per screen.** The headline in the editor, the achieved rate on the results.
- **No shadows or gradients.** Depth comes from section color, 1px hairlines and one frosted bar.
- **The main action stays in reach.** The sticky bar always holds Start test, Stop or Report.
- **Charts tell the truth.** Each axis keeps one unit, and the final partial second is left out of the lines (the totals still count it).

## Color

| Token | Light | Dark | Use |
|---|---|---|---|
| `--canvas` | `#FFFFFF` | `#1D1D1F` | Page, cards, fields |
| `--canvas-alt` | `#F5F5F7` | `#272729` | Alternate sections, footer |
| `--band` | `#272729` | `#000000` | Chart band |
| `--nav` | `#000000` | `#000000` | Top bar |
| `--label` | `#1D1D1F` | `#FFFFFF` | Primary text |
| `--label-2` | `#333333` | `#CCCCCC` | Secondary text |
| `--label-3` | `#6E6E73` | `#A1A1A6` | Placeholders, quiet chart lines |
| `--hairline` | `#E0E0E0` | `#424245` | Card edges, row separators |
| `--field-border` | `#86868B` | `#7A7A7A` | Outline of anything you can type in |
| `--accent` | `#0066CC` | `#2997FF` | Links, outlined buttons |
| `--accent-fill` | `#0066CC` | `#0066CC` | Filled buttons, switches, checkboxes |
| `--focus` | `#0071E3` | `#2997FF` | Focus ring, selected chip |
| `--warning` | `#A35400` | `#FFB340` | 4xx responses, dropped requests, success rate under 99% |
| `--negative` | `#C62828` | `#FF7B72` | 5xx responses, failures, form errors, success rate under 95% |

`.tile-dark` re-scopes these tokens to their on-dark values, so anything placed in the chart band adapts without its own rules. All text meets WCAG AA (4.5:1) in both themes.

**Chart lines:** blue for the line that matters most (completed requests, p99), white for p95, gray for p50 and the dashed target, red for failures. Lines are named at their right end instead of in a legend.

## Type

SF Pro through the system font stack, with Inter as the fallback. Weights are 400 and 600 only. Numbers use tabular figures.

| Role | Size / line height | Tracking | Weight |
|---|---|---|---|
| Main metric | 160 / 1.0 (104 on phones) | −0.0375em | 600 |
| Hero title | 56 / 1.07 (40 under 1068px, 34 on phones) | −0.28px | 600 |
| Section title | 40 / 1.1 (34, then 28) | 0 | 600 |
| Lead | 28 / 1.2 (24, then 21) | +0.196px | 400 |
| Card and bar title | 21 / 1.19 | +0.231px | 600 |
| Body | 17 / 1.47 | −0.374px | 400 |
| Caption, small button | 14 / 1.43 | −0.224px | 400 |
| Top bar, footer | 12 / 1.4 | −0.12px | 400 |

## Space and shape

- **Spacing:** 4, 8, 12, 17, 24, 32, 48px, and 80px above and below each section (48px on phones).
- **Content width:** 980px, with 24px side margins (20px on phones).
- **Radii:** 8px for compact elements, 18px for cards, full pills for buttons, chips and single-line fields. Sections have none.
- **Targets:** controls are 44px tall. Small buttons are 32px with a padded 44px hit area.

## Components

| Component | Look |
|---|---|
| Top bar | Black, 44px, scrolls away |
| Sticky bar | Frosted, 52px: title, secondary links, one filled button. On narrow screens the links move under the summary |
| Primary / secondary button | Filled blue pill / outlined blue pill |
| Plain button | Blue text |
| Main tabs | Outlined chips; the selected one gets a 2px blue ring that slides between them |
| Small switchers (body type, HTTP version) | Blue text links; the current choice is bold and neutral |
| Load settings | A card per value: label and one large editable number |
| Text fields | Outlined pills; the outline turns blue on focus and red on error |

## Motion

Movement uses springs, so it can be interrupted and redirected mid-flight. Damping ratio ζ = damping / (2·√(stiffness·mass)).

| Name | Stiffness / damping / mass | ζ | Used for |
|---|---|---|---|
| `press` | 760 / 44 / 0.9 | 0.84 | Buttons scale to 0.95 while pressed |
| `snappy` | 520 / 40 / 1 | 0.88 | Selected chip, switch, errors, popover, tooltip |
| `smooth` | 320 / 34 / 1 | 0.95 | Sheet, response panel, page change |
| `exact` | 300 / 35 / 1 | 1.0 | Counting numbers and progress (never overshoots the true value) |

- **Press:** feedback starts on pointer-down and the action commits on release, so dragging off cancels it.
- **Sheet:** follows the pointer. It dismisses on a flick faster than 500px/s or a drag past 40% of its width; otherwise it springs back.
- **Errors:** a short horizontal shake, an icon and text.
- **Reduced motion:** movement becomes instant, and the live indicators stop pulsing.
