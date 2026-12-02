# PantryCooks Palette

The colours come from the PantryCooks logo (light and dark versions, 2026-12-01), sampled from the image and then
tuned only as far as WCAG 2.2 AA requires. `themes.scss` beside this file holds the exact values; this page records
where each came from and what it measures. RP.0.4 installed `themes.scss` and `tokens.scss` into
`src/web/projects/pantry-cooks-ui/src/lib/styles/`; after that, the library files are the source of truth and this page
is updated with them.

## From the logo

| Logo element | Sampled | Role | Light token value | Dark token value |
|---|---|---|---|---|
| "Pantry" wordmark (deep teal) | `#005868`, `#004050` | Primary action, links, focus | `--pc-primary` `#0B5F6E` | `--pc-primary` `#4FC3D3` |
| "Cooks" wordmark (amber-orange) and the pot | `#F85000`, `#F8A000` | Commerce accent: cart, send to cart, missing items | `--pc-orange` `#C8430A` | `--pc-orange` `#FF8A4C` |
| Yellow pepper, "Cooks" highlight | `#F8A800`, `#F8B000` | Ratings, meal plan tone, "running low" | `--pc-amber` `#F2A900` | `--pc-amber` `#FFC53D` |
| Basil and herbs | `#104800`, `#2E7D32`-range | Pantry tone, "have" status | `--pc-basil` `#2E7D32` | `--pc-basil` `#7BD389` |
| Tomatoes | `#D82000`, `#C00000` | Cook mode tone, timers | `--pc-tomato` `#C42A1C` | `--pc-tomato` `#FF7A6B` |
| Cream outline of the wordmark | `#F8F0D8`, `#F8F0E0` | Light page; dark-theme text | `--pc-bg` `#FBF6EA` | `--pc-text` `#F3EEE2` |
| Dark logo background (teal-black) | `#001010`, `#081010` | Dark page | `--pc-text` `#13262B` (ink) | `--pc-bg` `#0B1A1D` |

The wooden board (warm brown) is not a token: it reads as a photograph's colour, not an interface colour.

## Semantic map

- **Primary** (teal) is the one action colour. Orange is never a second primary: it marks commerce (the cart count,
  "Send N items to cart") and missing items.
- **Pantry status** is fixed: have = basil, low = amber, missing = orange, always-have = neutral. Always a word and a
  glyph as well as the colour.
- **Area tones**: Pantry basil, Shopping list and grocery orange, Meal plan amber, Cook mode tomato; every other page
  untoned.
- **Text on a fill** uses that accent's `-on` token. Amber takes dark ink in both themes; white on amber is 2.0:1.
- **Danger** is its own red, distinct from tomato, so a destructive action never reads as "cook mode".

## Measured contrast (worst case)

Every surface means `--pc-bg`, `--pc-surface`, `--pc-surface-subtle`, `--pc-surface-raised` and `--pc-field-bg`.
Text pairs must be ≥ 4.5:1; `--pc-border-control` ≥ 3:1. Remeasure in `design-system.spec.ts` whenever a value changes.

| Theme | Pair | Ratio (worst surface) |
|---|---|---|
| Light | `--pc-text` on every surface | 13.36 (raised) |
| Light | `--pc-text-muted` on every surface | 5.97 (raised) |
| Light | `--pc-text-faint` on every surface | 5.05 (raised) |
| Light | `--pc-primary-text` on every surface | 6.22 (raised) |
| Light | `--pc-orange-text` on every surface | 5.25 (raised) |
| Light | `--pc-amber-text` on every surface | 5.48 (raised) |
| Light | `--pc-basil-text` on every surface | 5.63 (raised) |
| Light | `--pc-tomato-text` on every surface | 5.63 (raised) |
| Light | `--pc-danger` on every surface | 5.57 (raised) |
| Light | `--pc-border-control` on every surface | 3.17 (raised) |
| Light | `--pc-primary-ink` on `--pc-primary` | 7.30 |
| Light | `--pc-orange-on` on `--pc-orange` | 4.93 |
| Light | `--pc-amber-on` on `--pc-amber` | 7.80 |
| Light | `--pc-basil-on` on `--pc-basil` | 5.13 |
| Light | `--pc-tomato-on` on `--pc-tomato` | 5.68 |
| Light | `--pc-orange-text` on `--pc-orange-soft` | 5.29 |
| Light | `--pc-amber-text` on `--pc-amber-soft` | 5.83 |
| Light | `--pc-basil-text` on `--pc-basil-soft` | 5.64 |
| Light | `--pc-tomato-text` on `--pc-tomato-soft` | 5.43 |
| Light | `--pc-focus` on `--pc-bg` | 6.77 |
| Dark | `--pc-text` on every surface | 11.38 (raised) |
| Dark | `--pc-text-muted` on every surface | 7.28 (raised) |
| Dark | `--pc-text-faint` on every surface | 6.07 (raised) |
| Dark | `--pc-primary-text` on every surface | 6.32 (raised) |
| Dark | `--pc-orange-text` on every surface | 5.64 (raised) |
| Dark | `--pc-amber-text` on every surface | 8.35 (raised) |
| Dark | `--pc-basil-text` on every surface | 7.23 (raised) |
| Dark | `--pc-tomato-text` on every surface | 5.17 (raised) |
| Dark | `--pc-danger` on every surface | 5.17 (raised) |
| Dark | `--pc-border-control` on every surface | 4.18 (raised) |
| Dark | `--pc-primary-ink` on `--pc-primary` | 7.95 |
| Dark | `--pc-orange-on` on `--pc-orange` | 7.62 |
| Dark | `--pc-amber-on` on `--pc-amber` | 11.28 |
| Dark | `--pc-basil-on` on `--pc-basil` | 9.77 |
| Dark | `--pc-tomato-on` on `--pc-tomato` | 6.99 |
| Dark | `--pc-orange-text` on `--pc-orange-soft` | 6.33 |
| Dark | `--pc-amber-text` on `--pc-amber-soft` | 8.43 |
| Dark | `--pc-basil-text` on `--pc-basil-soft` | 7.09 |
| Dark | `--pc-tomato-text` on `--pc-tomato-soft` | 5.91 |
| Dark | `--pc-focus` on `--pc-bg` | 8.54 |
