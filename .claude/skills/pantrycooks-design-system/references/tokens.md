# PantryCooks Tokens

Before RP.0.3 installs the library, the seed values live beside this file:

- `themes.scss`: every semantic colour token, light, dark, print and the four area tones.
- `tokens.scss`: type, space, radius, motion, measures and layout scales (ported from CreatorPantry, renamed `--pc-*`,
  plus `--pc-target-min` 44px and `--pc-font-size-cook-step`).
- `palette.md`: where each colour came from in the logo and its measured contrast.

After installation the authoritative values live in:

- `src/web/projects/pantry-cooks-ui/src/lib/styles/tokens.scss`
- `src/web/projects/pantry-cooks-ui/src/lib/styles/themes.scss`

Semantic theme tokens: `--pc-bg`, `--pc-surface*`, `--pc-text*`, `--pc-border*`, `--pc-card-edge`, `--pc-field-bg`,
`--pc-primary*`, accents `--pc-orange*`, `--pc-amber*`, `--pc-basil*`, `--pc-tomato*` (each with `-soft`, `-text`,
`-on`), `--pc-rating`, pantry status `--pc-status-{have,low,missing,always}{,-soft,-text}`, tones `--pc-tone*`,
`--pc-skeleton-*`, `--pc-danger*`, `--pc-focus`, `--pc-scrim`, `--pc-ink-on-*` and shadows.

Do not duplicate values here. Add a missing semantic intent to both theme blocks and the print block, remeasure, then
consume the semantic name from components and features.
