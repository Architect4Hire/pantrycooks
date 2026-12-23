# PantryCooks Angular Design System

The installed Angular 22 design system is the visual source of truth. Do not create a parallel token set or shared-component library.

## Authoritative paths

- Direction and accessibility: `src/web/DESIGN-SYSTEM.md`
- Web workspace instructions: `src/web/CLAUDE.md`
- Library: `src/web/projects/pantry-cooks-ui/`
- Public API: `src/web/projects/pantry-cooks-ui/src/public-api.ts`
- Tokens: `src/web/projects/pantry-cooks-ui/src/lib/styles/tokens.scss`
- Themes: `src/web/projects/pantry-cooks-ui/src/lib/styles/themes.scss`
- Global styles: `src/web/projects/pantry-cooks-ui/src/lib/styles/global.scss`
- Showcase: `src/web/src/app/showcase/`
- Palette seed: `.claude/skills/pantrycooks-design-system/references/` (`themes.scss`, `tokens.scss`, `palette.md`) — what RP.0.4 installed; the library files above now win

## Visual contract

PantryCooks should feel like the logo: a warm, busy kitchen — a bright pot, fresh produce, a cream-edged wordmark —
with a calm, readable tool underneath. `Fredoka`, a rounded display sans that echoes the logo's chunky wordmark, sets
every heading through `--pc-font-display`; `DM Sans` is used for controls, labels, content and data.

The palette is the logo's (`references/palette.md` has every value and its contrast):

- **Pantry teal** (the "Pantry" wordmark) is the primary action colour, links and focus: `--pc-primary*`.
- **Cooks orange** (the "Cooks" wordmark and the pot) is the commerce accent — the cart, "Send to cart",
  "Add missing to list" counts — and never a second primary: `--pc-orange*`.
- **Basil**, **amber** (the pepper) and **tomato** are the remaining accents: `--pc-basil*`, `--pc-amber*`,
  `--pc-tomato*`. Star ratings are amber.
- **Pantry status** has four fixed semantic tokens used by every match chip, banner and card bar and nowhere else:
  `--pc-status-have*` (basil), `--pc-status-low*` (amber), `--pc-status-missing*` (orange) and
  `--pc-status-always*` (neutral). Status is always a word and a glyph as well as a colour.
- Light surfaces are the logo's cream outline (`#FBF6EA` page, white sheets) with teal-ink text; dark surfaces are the
  logo's deep teal-black (`#0B1A1D` page) with cream text. The dark theme is **tinted teal on purpose**, unlike
  CreatorPantry's neutral charcoal: it is the logo's own dark background.

A sheet — card, dialog, lightbox — is edged with `--pc-card-edge`, and every control a user types into or picks from
(field, select, checkbox, radio mark, secondary button) with `--pc-border-control` (3:1 on every surface).

Theme is applied with `data-pc-theme="light|dark"` on `<html>`. `PcThemeService` manages system preference and
persistence. Never create separate light/dark component markup. Print always uses the light palette.

An area's tone is applied with `data-pc-tone="basil|orange|amber|tomato"`, set by the route's `data: { tone }` on the
page frame and never by a feature (the page contract's `tone` rule): Pantry basil, Shopping list and grocery orange,
Meal plan amber, Cook mode tomato, every other page none. Parts draw with `--pc-tone`, `--pc-tone-soft`,
`--pc-tone-text` and `--pc-tone-on`, which are the primary's when no tone is set. A tone marks the area, never the
primary action or a status. An accent as text is `--pc-<accent>-text`, never the raw accent. Text on an accent fill is
`--pc-<accent>-on` (amber takes dark ink in both themes). Loading draws the shape of what is coming (`pc-skeleton`,
with no spinner), and a busy button or a running process's status pill draws `pc-spinner`; entrance motion is
`pcEnter`'s. `src/web/DESIGN-SYSTEM.md` has the rules.

Consumers `@use` the SCSS foundation exactly once, in this order:

```scss
@use "@pantry-cooks/ui/styles/tokens";
@use "@pantry-cooks/ui/styles/themes";
@use "@pantry-cooks/ui/styles/global";
```

## Public API

The library ports CreatorPantry's components, renamed `Pc*` / `pc-`, as its baseline, and adds the PantryCooks parts
below them. RP.0.4 built every part listed here; `public-api.ts` is the record
and this list is kept in step with it.

- `PcThemeService`
- `PcButtonComponent`: `primary | secondary | ghost | text | danger`; `sm | md | lg`; optional full width; `busy` sets `aria-busy` while its action is in flight and draws `pc-spinner` before the label at full strength, still under reduced motion (the label and `disabled`/`aria-disabled` stay the consumer's; a feature draws no spinner of its own). The page contract's `button-busy` rule fails a template that writes `aria-busy` on a `pcButton` itself
- `PcCardComponent`: standard, interactive, flush and `featured` surfaces; on paper it is its content, with no edge, fill, shadow or padding. `featured` (also on `pc-topic-card`) is the one topic on a page that matters most — the tool's tint mixed with the sheet, edged in the tool's colour — and a page has at most one
- `PcBadgeComponent`: `neutral | success | basil | orange | amber | tomato`
- `PcFieldComponent`: label, hint, required, error, warning, projected native control; wires `aria-describedby` (hint, error, warning), `aria-invalid` while an error shows and `aria-required` onto that control so the hint and the `*` are not visual only. A warning is advice and never marks the control invalid
- `PcProgressComponent`: labeled bounded progress
- `PcDialogComponent`: modal shell, title/description, action projection, close event; traps Tab, locks page scroll, returns focus
- `PcDrawerComponent`: one task beside the page it is about — slides in from the right over a scrim, `heading`, optional `description`, `standard | wide`, a body that scrolls on its own, `[pcDrawerActions]` footer. Modal with the page `inert`; focus trapped and returned; a full-screen sheet at `40rem` and narrower. Escape, the scrim and the close control emit `closeRequested` and never close it, so a consumer can confirm a discard through `ConfirmService` first. Moves itself to `<body>` while open. Not a dialog variant: `DESIGN-SYSTEM.md`, "A drawer, a dialog or a page", says which to use
- `PcLightboxComponent`: one picture shown large — `heading`, optional `description`, the consumer's own projected `<img>` held to the window and to its own pixels, `[pcLightboxCaption]` and `[pcLightboxActions]`. Never takes a URL: the feature authorises and loads its own bytes. Modal like `pc-dialog`; Escape, the scrim and the close control emit `closeRequested` and never close it. Knows one picture — moving through a set is the consumer's. Opened from a "View larger" button beside the picture, not from the picture. Use it rather than a `pc-dialog` with a picture in it
- `PcConsentBarComponent` (`pc-consent-bar`): the consent banner's place — a region named by its `heading`, held to the window's bottom edge (`placement="viewport"`, or `inline` where it stands), projected words and `[pcConsentBarActions]`. Not a dialog: it traps nothing and the page stays usable; while shown, the document's `scroll-padding-bottom` is its height, so focus is never hidden under it (WCAG 2.4.11). Fixed, it shifts nothing when it arrives. The words and what an answer does are the feature's (`core/consent/`, RP.0.8)
- `PcQuickActionComponent`: user-tool action card with tone and activation event
- `PcStatusPillComponent`: `neutral | progress | success | warning | error | stale`, distinct glyph per tone plus required text; `busy` draws `pc-spinner` in place of the glyph for a process running now — opt-in, never implied by `progress`, and off when the page no longer knows it is running
- `PcListShellComponent`: domain-neutral list/table frame — heading, actions/pagination slots, loading/error/empty/ready states; no columns or data. Error is an error `pc-notice` (`role="alert"`, held to `--pc-measure-prose`) saying `errorMessage` (or "This list could not be loaded."), with a projected `[pcListShellErrorActions]` — a "Try again" — under its sentence, never in the pagination footer; offer one only when a retry can help (the problem's `retry` is not `none`). Loading draws `pc-skeleton` in `loadingLayout` `rows` (default) or `cards`, or a projected `[pcListShellLoading]` (a board's columns), with one visually hidden status sentence; the ready content scrolls in a positioned region, so a `.pc-sr-only` table header cannot widen the page; while not ready the pagination footer is offscreen (said, not shown)
- `PcEnterDirective` (`[pcEnter]`): what has just arrived, fading in and rising `--pc-enter-distance` over `--pc-duration-enter`, once. It marks the element `data-pc-enter` and `global.scss` holds the `pc-enter` keyframes; everything created in one change-detection pass is one arrival, landing in creation order `--pc-enter-stagger` apart, capped at five steps. Nothing moves or waits under reduced motion, nothing is hidden without the sheet or on paper, focus arriving ends it early (`:focus-within` synchronously, then the directive), and nothing re-animates — a cancelled animation clears the mark too. The library applies it — a `pc-list-shell`'s ready content, a `pc-generated` result, a group of `pc-option-card`s; no page does today, and the page contract's `enter` rule guards the entrance tokens, the `pc-enter` keyframes and `data-pc-enter`, not the directive itself
- `PcLoadingBarComponent` (`pc-loading-bar`): a wait with no shape yet — the shell's top-bar edge while a navigation lasts past `delay` (200ms). `active`, `label` said once through a hidden status, `--pc-primary`, still under reduced motion. Driven by the router's `currentNavigation`, never HTTP; a page does not use it — a page's reads draw `pc-skeleton`
- `PcSpinnerComponent` (`pc-spinner`): something on its way — one arc of a thin ring, `1em` in `currentColor`, `aria-hidden`, still under reduced motion, paced by `--pc-duration-spinner`. The one spinner, for something happening now: a busy `pcButton` draws it before its label, and a busy `pc-status-pill` in place of its glyph. A loading region draws `pc-skeleton`, not a spinner. The page contract's `spinner` rule fails a feature that draws its own
- `PcSkeletonComponent`: what is loading, held as the space of a `line`, `block`, `circle` or `card` (a media-card silhouette, as a card grid), `count` of them, drawn in `--pc-skeleton-base` with a band of `--pc-skeleton-shine` sweeping across it over `--pc-duration-sweep` (still under reduced motion), and no spinner — a region of several skeletons is one thing arriving, not several spinners — so nothing jumps when the content lands. `aria-hidden` — the loading region owns `aria-busy` and its one status sentence. Use it rather than a "Loading…" sentence, a spinner or a `.skeleton` in a feature stylesheet
- `PcTabsComponent` / `PcTabPanelComponent`: ARIA tabs pattern, roving tabindex, disabled tabs, lazy-mounted panels
- `PcToolbarComponent`: search/filters/actions/overflow slots, loading/disabled states, roving-tabindex keyboard nav; the search slot takes the line's room up to `--pc-measure-field`, and an empty slot takes none
- `PcEmptyStateComponent`: title/description, `illustration` (one of the drawn set; wins over the older `icon` glyph), projected actions slot, `first-use | no-results` variants. Drawn, a first use is the roomy layout in `--pc-tone-text`; no-results stays compact and uses `search`
- `PcIconComponent` (`pc-icon`): a control's picture — `trash` for removing, `warning` beside a line that needs a second look, `menu` and `close` for the shell's menu on a phone, `more` (three dots) for a `pc-overflow-menu`, `check` for something confirmed (the test kitchen's Tested badge), `plus` and `minus` for a count, `chevron-up` and `chevron-down` for moving a thing up and down an ordered list (an article's blocks), `timer` for a step's timer, `bookmark` for saving a recipe — a line icon in `currentColor`, `1.25em`, `aria-hidden` so its button carries the name (`aria-label` on an icon-only `pcButton`). Grown one icon at a time. Use it rather than an inline `<svg>` in a feature
- `PcIllustrationComponent` (`pc-illustration`): the drawn set — `recipe`, `picture`, `pantry`, `basket`, `article`, `calendar`, `pot`, `search`, `sparkle` — inline SVG in `currentColor`, `aria-hidden`, `--pc-illustration-size` (7rem). Drawn for this library; no claims on food. Use it rather than an `.illustration` or a drawing in a feature
- `PcUploaderComponent`: browse/drag-drop shell, per-item queued/uploading/success/error rendering, retry/cancel/remove — no transport of its own
- `PcDiffLegendComponent`: legend for `added | removed | changed | moved | unchanged | warning | selected`; presentation only, no diff computation
- `PcToastRegionComponent`: polite/assertive toast region, auto-dismiss with hover/focus pause, dedup, persistent warning/error
- `PcComboboxComponent`: type-ahead over a supplied list — WAI-ARIA combobox keyboard, `aria-activedescendant`, announced result count, `restricted`/`free-text` modes, `filterLocally` for server-filtered lists, an optional `name` so a plain GET form submits it with JavaScript off. No fetching, no domain vocabulary; composes inside `pc-field`
- `PcCheckboxComponent`: labelled checkbox with a drawn control — glyph for checked, 44px label target, token-driven in both themes; the native input stays focusable and announced, and with `name`/`value` a plain GET form submits it (a filters panel with JavaScript off). An optional `count` draws the server's figure at the line's end, read with `countLabel`'s noun ("1,204 recipes") so it is never a bare number, 0 included. Use it rather than a bare `input[type=checkbox]`, which the theme's `color-scheme` paints as a dark filled box in dark mode
- `PcAnchorNavComponent`: in-page destination nav (label + optional detail); tabbable links, not a tablist; emits the activated item and leaves scrolling and focus to the consumer; renders nothing when empty
- `PcFilterPanelComponent` / `PcFilterGroupComponent` (`pc-filter-panel`, `pc-filter-group`): a library's filters beside its results — a column at their left, always open, where the panel is wide (52rem, its own width); a native `<details>` above them, folded, its summary the name and `activeLabel` ("Filters, 2 on"), where it is narrow, so it opens with JavaScript off. Each filter a `<fieldset>` named by its `legend`; the results in `[pcFilterPanelResults]`, "Clear all" in `[pcFilterPanelActions]`. The page contract's `filter-panel` rule fails a feature that draws its own
- `PcFormSectionComponent`: one named part of a form — heading at `headingLevel` (2 by default; a section inside a `pc-topic-card`, which is a step of a flow, passes 3, so the headings do not repeat a level), optional intro, optional server `problem` about the whole part, projected fields. Names its own region, describes the section by the problem while one shows, `tabindex="-1"` for a form that reveals it, and caps directly projected fields at `--pc-measure-field`
- `PcFieldRowComponent`: a line of short fields sharing the width, wrapping to as many columns as fit; `minColumn` widens the floor and `columns` holds the row to the measure in equal columns (a row of quantities; opt-in)
- `PcChoiceGroupComponent`: a set of answers as selectable tiles — one answer or several, an optional `max` that disables the rest at the cap, `layout="fit"` for short options, label/hint/example per option, and `legend` to show the group's own `label` above it (hidden from a screen reader, which already hears it as the group's name) where the group is one of several in a form and the surrounding section does not name it — a recipe's tags, a facet to a group, RP.3.5. Drawn like `PcCheckboxComponent` and for the same reason; the real input stays focusable and announced, so arrow keys and `Space` remain the browser's. Use it rather than hand-drawing radio rows in a feature stylesheet
- `PcNoticeComponent`: one sentence about the thing on screen — `neutral | success | warning | error`, each with a glyph as well as a fill, a replaceable `glyph`, and `quiet` for a live region that must exist before it has text. The consumer owns `role`; content is projected, so an inline action sits in the sentence it belongs to
- `PcGeneratedLabelComponent` / `PcGeneratedComponent` (`pc-generated-label`, `pc-generated`): what a model made, said in words picked by `kind` — "Drafted by AI", "Made by AI", "Read by AI" — beside a ✦, with an optional `provenance` line the feature writes (never a prompt body). The label alone where the output already has an edge; the surface, a group named by its label with `[pcGeneratedActions]` last, where it has none. Dashed neutral edge, no tone. Presentation only. Use it rather than a badge or a sentence of a feature's own, which the page contract's `generated` rule fails
- `PcPageHeadComponent`: the top of a page and the owner of its one `h1` (the shell prints none) — `heading`, optional `lede`, slots for a breadcrumb, badges, the primary action, the section's icon (`[pcPageHeadIcon]`, on a `--pc-tone` tile) and a detail page's own picture (`[pcPageHeadMedia]`, the consumer's `<img>`, 4:3, beside the title when wide) that take no room when empty; the rule under it is `--pc-tone-rule`; on paper the breadcrumb, the picture, the tile and the actions are left off, the title takes the full width, and the title and lede are set in points; `focusHeading()` for a page that has just replaced what the user was acting on. The title is `--pc-font-size-title` on every page
- `PcBackLinkComponent` (`a[pcBackLink]`): the breadcrumb link, on the consumer's own `<a>` so the library names no route; its text is the destination, not "Back to…"
- `PcCardGridComponent` (`ul[pcCardGrid]`): a list of cards as a grid — as many columns as fit, one at a narrow width; `minColumn` widens the floor, and `flow="masonry"` lets each card keep its own height and packs the columns, for cards that are each as long as they need to be and whose order is a ranking rather than a sequence (a set of topics to start from). A library of cards stays a grid, the home feed's rows of recipes included, because a cook scanning a shelf of pictures reads along the rows (`DESIGN-SYSTEM.md`, "A grid of cards", which is the source of truth this line follows). Use it rather than a `.grid` in a feature stylesheet
- `PcBoardComponent` / `PcBoardColumnComponent` (`[pcBoard]`, `pc-board-column`): a library sorted into a few named, ordered columns — side by side when they fit, below one another when they do not, never scrolling sideways. Each column is a region named by its `heading`, says its `count` in words (`countLabel`), takes the feature's own `<ul>` and a `[pcBoardColumnFooter]`. No drag handling: moving a thing, by pointer and by keyboard, is the feature's. Use it rather than a `.board` or `.lane` in a feature stylesheet
- `PcMediaCardComponent`: one thing in a library shown by its picture — projected picture (when there is none, or while the projected element is marked `data-pc-picture-pending`, a gingham panel on `--pc-tone-panel` with the `illustration` named, or the one `glyph` maps to; the picture leans in on the title's hover or focus, still under reduced motion), the consumer's own link as the title at `headingLevel`, `description`, badges, a default slot for facts, and `[pcMediaCardActions]` last for an action that does not open the thing. Never takes a URL: the feature authorises and loads its own bytes
- `PcOptionCardComponent` (`pc-option-card`): one choice among several compared side by side in `ul[pcCardGrid]` — heading, up to three key `facts` as tags (more move into the disclosure, never dropped), a `summary`, an always-shown default slot, `[pcOptionCardDetail]` behind a native disclosure, and one button named with the heading that emits `chosen`. `selected` is an edge, a ✓ and "Chosen", with the button left focusable and `aria-disabled`; `disabled` (with a `disabledReason` said under the button) keeps an option compared but not on offer, focusable, faded and emitting nothing. An action, not a form value: a form's answer is `PcChoiceGroupComponent`. The page contract's `option-card` rule fails a feature that draws its own
- `PcStatTileComponent` (`pc-stat-tile`): one figure read at a glance — the server's count as the feature formats it (`value`), what it counts in words (`label`), read as one sentence and never a bare number, an optional `context` sentence and `[pcStatTileLink]`. Bold sans, ink, no arithmetic, no unit, no trend arrow unless the server sends the comparison. Sized by the tile, `--pc-font-size-2xl` its ceiling. The page contract's `stat-tile` rule fails a feature that draws its own
- `PcTopicCardComponent`: one topic on a detail page — a `pc-card` holding a region named by its `heading`, a body held to `--pc-measure-prose` (`wide` lifts it for a table), an optional `[pcTopicCardMenu]` corner for a `pc-overflow-menu`, and an actions slot placed last. `headingId` lets the page label something else by the same heading; `featured` passes to its card. On paper it flows as blocks and keeps its heading with what follows
- `PcFactsComponent` / `PcFactComponent` (`dl[pcFacts]`, `div[pcFact]`): term-and-value pairs as a real description list — `stacked` on a detail page, `inline` on a card, `across` for a strip of a few short figures side by side (a recipe's yield and times under its head); each value is projected, and `prose` keeps the user's line breaks. Use it rather than a `.facts` in a feature stylesheet
- `PcSearchFieldComponent` / `PcSelectFieldComponent`: a toolbar's search box and its filter or sort — the consumer's own native `<input type="search">` or `<select>`, named by a `label` that is announced but not shown, drawn at 44px. No fetching; value and events stay in the feature
- `PcValidationSummaryComponent`: every problem with a form in one place, each a button that takes the user to its field — `issues` of `{ path, message, severity: error | warning | info }`, optional `labelOf(path)`, `announce` (false when the form's own banner is the live region), `issueSelected` output, `focus()`. A plain bulleted list with no heading, errors first; advice says so in a word and is not announced, so severity is never colour alone. Presentation only: the form says which issues exist and reveals the field. Fed from `FormValidator` (`src/app/core/forms/`), which is where client rules, warnings and the server's `fieldErrors` meet
- `PcStepperComponent`: the steps of a flow in order — `label`, `steps` of `{ id, label, status }` (`upcoming | current | done | skipped`); each state said in a word and a glyph, the current row `aria-current="step"`. A read-out, not navigation: no outputs, and the consumer owns the `<nav>` around it. Use it rather than a `.step-list` in a feature stylesheet
- `PcMenuSelectComponent` (`pc-menu-select`): a choice among a few named answers drawn in the theme — a button showing the current answer that opens a WAI-ARIA menu of `options` (`menuitemradio`, one checked, with a ✓) and `actions` (`menuitem`, below a divider). Controlled: `value` is the consumer's, `selected` emits the picked value, `actionChosen` an action's id. Arrow keys, Home/End, Escape returns focus, Tab or a press outside closes. Use it where a native select's OS-painted open list would clash (the household switcher); a toolbar filter or form field stays a native select in `pc-select-field` / `pc-field`
- `PcOverflowMenuComponent` (`pc-overflow-menu`): a few optional extras behind one three-dot button — a note to attach to a plan day, the settings of a list — for the top-right corner of a card, placed by `pc-topic-card`'s `[pcTopicCardMenu]` slot. A required `label` names the button and the list (three dots say nothing); `items` of `{ id, label }`; `itemChosen` emits the id. Each item does something, usually opens a `pc-drawer`, rather than choosing a value (that is `pc-menu-select`). Menu-button pattern, focus back on the button before `itemChosen`, 44px, and nothing drawn when `items` is empty. An extra that has been used shows on the page, never only in the drawer. A feature draws no ellipsis button or popup of its own
- `PcSheetComponent` (`pc-sheet`) / `PcRuledListComponent` (`ul[pcRuledList]`, `ol[pcRuledList]`): a sheet to read down — paper (`--pc-surface-subtle`, a chunky `--pc-border-strong` outline and hard edge, a margin rule and punched holes; no texture or handwriting) holding projected content, with rows ruled by a ruled list on the consumer's own `<ul>`/`<ol>` (a dashed rule under each row, under its last line when it wraps; a round tone dot for a `<ul>`, a numbered tone bubble for an `<ol>`, showing an `<li value>` as its own number so a method numbers across its groups). On paper the sheet is its rows (no outline, fill, margin rule or holes), and the list's dots are outlines and its numbers ink, a row never split across sheets. Use them rather than a `.ingredient-lines`/`.method-steps` or paper of a feature's own, which the page contract's `ruled-list` rule fails
- `PcChipGroupComponent` / `PcChipComponent` (`[pcChipGroup]`, `button[pcChip]`): a filter with a few fixed answers as a named row of toggles — `pressed` sets `aria-pressed` and a look that is not colour alone; `(click)` and whether one or several may be on stay the consumer's. Use it rather than a `.chip` in a feature stylesheet; a filter with many or server-read answers is a `pc-select-field`

### PantryCooks parts (from the mockups)

- `PcPantryStatusComponent` (`pc-pantry-status`): one line's match — `have | low | missing | always`, a glyph and a
  word on `--pc-status-*`; the server's state, never computed in the browser
- `PcPantryMatchComponent` (`pc-pantry-match`): the recipe page banner — "You have N of M ingredients", a labelled
  `pc-progress`, the missing and low lines in words, and one projected action ("Add 3 missing to list")
- `PcMatchBarComponent` (`pc-match-bar`): a search card's compact "You have N of M · K to buy" with its bar; `good`
  (≥ 75%) draws basil, otherwise neutral
- `PcServingsStepperComponent` (`pc-servings-stepper`): a labelled − value + control, 44px buttons, an `output`
  announced politely, bounded by `min`/`max`; emits the new count and does no scaling
- `PcSegmentedComponent` (`pc-segmented`): two to four mutually exclusive answers as a pressed-button group (US /
  Metric); `aria-pressed`, not a tablist
- `PcSwitchComponent` (`pc-switch`): an on/off setting with `role="switch"`, a visible label by id, and a look that is
  not colour alone ("Cook from my pantry")
- `PcTimerButtonComponent` (`pc-timer-button`): "Start 15-min timer" on the tomato tone; running, paused and done
  states; the timer itself is the consumer's service. `duration` names a length that is not whole minutes in the
  consumer's words ("Start 1 min 30 sec timer", RP.2.4)
- `PcRatingComponent` (`pc-rating`): stars as a read-out (`aria-label="4.8 out of 5"`) or an input (radio group);
  amber; the count beside it is the consumer's text
- `PcTokenChipComponent` (`pc-token-chip`): a removable filter token — `include | exclude | active` — with a labelled
  remove button ("Remove filter: Gluten-free")
- `PcRecipeCardComponent` (`pc-recipe-card`): a `pc-media-card` for a recipe — picture, Tested badge, save toggle,
  title link, rating, time and level facts, optional `pc-match-bar`, and an actions slot (Add to plan, add to list)
- `PcCheckRowComponent` (`pc-check-row`): a checkbox line for prep check-off and shopping lists — label, optional
  quantity, optional trailing status; a checked line is struck through and dimmed, and still announced. In a
  `ul[pcRuledList]` its box takes the row's dot (RP.2.5); on paper it is its words, with no box and nothing struck. A status with no room beside the words takes a line of its
  own, so the words are never squeezed (RP.5.2, PC-420); `trailing` keeps a status that is controls at the row's end
  there too (RP.5.3)
- `PcAisleGroupComponent` (`pc-aisle-group`): a named group of `pc-check-row`s under an uppercase aisle label
- `PcPlanDayComponent` (`pc-plan-day`): one day of a plan — day, meal, note, `today` and `empty` states
- `PcCountBadgeComponent` (`pc-count-badge`): the header cart count on `--pc-orange`, read with its button's label
- `PcAvatarComponent` (`pc-avatar`): a person's initials on the primary's tint, or the consumer's projected
  `<img pcAvatarPicture>` (never a URL); `sm | md | lg`; a named `role="img"`, or `decorative` beside the name in text

Use these exports from `@pantry-cooks/ui`; deep imports from `src/lib` are defects.

## Extension rules

1. Classify work as token, primitive, reusable component, pattern, or feature composition.
2. Search the public API and existing source before adding anything.
3. Prefer composition over variant growth.
4. Define selector, typed signal inputs/outputs, content projection, ARIA, states, and responsive behavior first.
5. A new component keeps its template and styles in their own files beside its class — `name.component.html` and `name.component.css`, referenced through `templateUrl` and `styleUrl` — in the library and in a feature alike, as `pc-field`, `pc-spinner` and `pc-loading-bar` do. A spec's test host may stay inline, and the existing components whose templates are inline are not moved for this alone.
6. Reusable, domain-neutral UI belongs in `projects/pantry-cooks-ui`; recipe, pantry, list, plan and community workflows remain in feature folders.
7. Use semantic `--pc-*` tokens. If a semantic intent is missing, add it to both themes.
8. Update the showcase, documentation, and `public-api.ts` for public changes.
9. Run `npm test` from `src/web/`: `scripts/check-page-contract.mjs` runs first and fails on a page that redraws a part listed above. A new part that features were drawing privately gets a rule there in the same change.
10. Verify WCAG 2.2 AA, keyboard operation, visible focus, screen-reader naming, 200% zoom, narrow layout, long content, both themes, reduced motion, and server-side rendering (no browser API touched during SSR).

Generated `dist/` output and `node_modules/` are never committed.
