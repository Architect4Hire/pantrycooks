# PantryCooks visual system

This is the design contract for `@pantry-cooks/ui`, installed by RP.0.4. It was ported from CreatorPantry's, whose
library, theme mechanism, page contract and rules PantryCooks keeps (`.claude/rules/design-system.md`). Where a
paragraph below explains a rule by the CreatorPantry page it came from — DAM, Image Studio, My Week — the rule holds
here as written; the example is replaced by a PantryCooks page as that page is built.

## Direction

PantryCooks should feel like its logo: a warm, busy kitchen — a bright pot, fresh produce, a cream-edged wordmark —
with a calm, readable tool underneath. Home cooks find, plan, shop and cook here, often on a phone with wet or
floury hands, so everything they press is at least 44px (`--pc-target-min`) and everything they read holds AA in
both themes.

`Fredoka`, a rounded display sans that echoes the logo's chunky wordmark, sets every heading through
`--pc-font-display`; `DM Sans` sets controls, labels, content and data. Both are self-hosted (see "Fonts and the
document CSP").

The palette is the logo's, with every value and its measured contrast in
`.claude/skills/pantrycooks-design-system/references/palette.md`:

- **Pantry teal** (the "Pantry" wordmark) is the one action colour, and the colour of links and focus:
  `--pc-primary*`.
- **Cooks orange** (the "Cooks" wordmark and the pot) is the commerce accent — the cart, "Send to cart", the header
  count — and never a second primary: `--pc-orange*`.
- **Basil**, **amber** (the yellow pepper) and **tomato** complete the set: `--pc-basil*`, `--pc-amber*`,
  `--pc-tomato*`. Star ratings are amber (`--pc-rating`), and amber is also the warning colour, so orange keeps
  meaning commerce.
- **Pantry status** is four fixed families used by every match chip, banner and bar and nowhere else:
  `--pc-status-have*` (basil), `--pc-status-low*` (amber), `--pc-status-missing*` (orange) and
  `--pc-status-always*` (neutral). A status is always a word and a glyph as well as a colour.

Light surfaces are the logo's cream outline — a `#FBF6EA` page, white sheets — with teal-ink text. The dark theme is
the logo's own deep teal-black (`#0B1A1D` page) with cream text, **tinted teal on purpose**, unlike CreatorPantry's
neutral charcoal. In both, the food photography carries the strongest colour on a page.

## Layers

1. Primitive tokens define scale: spacing, type, radii, motion (including the entrance, `--pc-duration-enter`, `--pc-enter-distance`, `--pc-enter-stagger`, the loading bar's and a skeleton's sweep, `--pc-duration-sweep`, and a busy button's spinner, `--pc-duration-spinner`), z-index (`--pc-z-topbar` < `--pc-z-overlay` < `--pc-z-modal`), the site header's height (`--pc-topbar-height`), and the page frame (`--pc-page-gutter`; `--pc-page-width-reading`, `-standard`, `-wide`; `--pc-page-top`, `--pc-page-bottom`, `--pc-page-stack`; the public names for the same, `--pc-public-*`) — see "Composing a page" — the drawer's two widths (`--pc-drawer-width`, `--pc-drawer-width-wide`), and a sheet's inside edge (`--pc-card-padding`, `--pc-space-6`, `--pc-space-4` at `40rem` and narrower) — see "On a phone".
2. Semantic theme tokens define intent: background, surface, text, border, primary, status, `--pc-ink-on-accent` (readable text/icon color for any solid accent background), `--pc-scrim` (modal backdrop), `--pc-ink-on-scrim` (text set over a photograph under the scrim), `--pc-border-control` and `--pc-field-bg` (a control's edge and a field's fill; the edge — of a field, a select, a checkbox's box, a radio's mark, a secondary button — holds 3:1 against the fill and every surface, WCAG 1.4.11, and specs check it as a token and as each control paints it), `--pc-card-edge` (the edge of a sheet — card, dialog, lightbox — a hairline in light and a stronger line in dark, where the sheet's fill barely stands off the page), `--pc-focus` (the focus ring — opaque, and held at 3:1 against every surface it is drawn over by the same rule and its own specs; see "The focus ring"), three shadows (`-sm` resting, `-md` lifted on hover, `-lg` floating), each accent as text and as the ink on its own fill (`--pc-orange-text`, `--pc-amber-text`, `--pc-basil-text`, `--pc-tomato-text` and their `-on` tokens, beside `--pc-primary-text` and `--pc-primary-ink`; amber takes dark ink in both themes), the four pantry statuses (`--pc-status-have*`, `-low*`, `-missing*`, `-always*`), `--pc-rating`, and a tool's tone (`--pc-tone`, `--pc-tone-soft`, `--pc-tone-text`, `--pc-tone-on`, selected by `data-pc-tone`; see "Warmth inside the app"), and a skeleton's resting shape and the band of shine that sweeps across it (`--pc-skeleton-base`, `--pc-skeleton-shine`), seen on the page and a sheet but held to no text ratio, since a skeleton is decorative.
3. Angular primitives implement interaction and accessibility. A new one — and a new feature component — keeps its template and styles in their own files beside its class (`name.component.html` and `name.component.css`, through `templateUrl` and `styleUrl`), as `pc-field`, `pc-spinner` and `pc-loading-bar` do. A spec's test host may stay inline, and the older parts whose templates are inline are not moved for this alone.
4. Feature compositions combine primitives for the recipe page, search, the pantry, shopping lists, meal plans, cook mode, community and the editorial CMS. They live in `src/app/public/` and `src/app/features/`, never in the library.

## Theme contract

Set `data-pc-theme="light|dark"` on `<html>`. `PcThemeService` manages this attribute, respects system preference, and persists the user's explicit choice. Never create separate component markup for dark mode.

Print is always light. Browsers leave backgrounds off a printed page, so `themes.scss` puts a dark theme back on the light palette under `@media print`; a feature never needs to know which theme it was printed from. A feature that prints — a recipe, a shopping list — lays out only its own content: sizes in points, outlines rather than fills, `break-inside: avoid` on anything that must not split across sheets, and a `screen-only` class on its own controls. The signed-in shell, when it arrives, hides its own chrome on paper.

On paper a library part is its content (RP.1.11, PC-166). `pc-card` and `pc-sheet` print without their edge, fill, shadow or padding, and the sheet without its margin rule and holes. A ruled list draws its dots as outlines and its numbers in ink, because a fill does not print, and keeps each row on one sheet. `pc-topic-card` flows as blocks and keeps its heading with what follows. `pc-page-head` leaves off its breadcrumb, picture, tile and actions. The head's title (20pt), its lede (11pt) and a topic card's heading (13pt) are set in points on paper, so a page that prints sets its own body size and reaches into no part. Every printed sheet has a half-inch margin from `global.scss`'s `@page`, which suits Letter and A4 alike. A page that prints chooses what goes on paper rather than what stays off it: the recipe page marks its printable parts `on-paper`, so an ad or a reviews card added later stays off paper unless it asks to be on it. A spec cannot switch to print media; it flips each `@media print` rule to `all` where it stands, which keeps the cascade in order, and reads the computed style.

## Content hierarchy

- Display rounded sans (Fredoka): page titles, card and section headings, editorial quotes. Weight 500, untracked (`--pc-tracking-display`).
- Sans semibold: controls, labels, item titles, metrics. A button's label is `--pc-font-size-control`.
- Muted sans: metadata and supporting copy.
- Uppercase micro-label, tracked at `--pc-tracking-kicker`: a category line, as a blog sets one over a headline. The breadcrumb (`pcBackLink`) is where it appears; it is not for emphasis.
- The page title is one size on every page: `--pc-font-size-title` (fluid, about 2.1rem on a phone to 2.9rem on a wide screen), Fredoka at weight 500. It is the `h1` `PcPageHeadComponent` prints, over a hairline that closes the head off from the page, and a card heading on the same page sits a step below it at `--pc-font-size-xl`.
- A public page's one headline — the landing hero's `h1` — is the exception, and the only one: `--pc-font-size-display` (40px on a phone to 76px on a wide screen) at `--pc-leading-display`, Fredoka at weight 600, still untracked. It never appears in the signed-in app. One phrase in it may carry a hand-drawn underline in a fruit accent; the underline is decoration and the sentence reads the same without it.
- **A public page reads at one size.** Every piece of body copy on the landing page — a card's paragraph, a
  section's intro, a bullet, the proof note under the CTAs, the footer's links — is `--pc-font-size-lg`, the size
  of the hero's lede. A marketing page is skimmed, and a section that shrinks its text to fit more in reads as
  busy and is harder to read, so nothing on it steps down to `--pc-font-size-sm`, `-md` or `-xs`. Headings step
  up from that body size, not down to meet it: a section heading is `--pc-font-size-title`, and a card, step or
  panel heading `--pc-font-size-xl`. A figure the page is built around — a price — may be larger still. What is
  exempt is anything that is not body copy: a control keeps the control scale (a button's label, a tab), and so
  does a one-word status in a `pc-badge`. A badge carrying a whole sentence is body copy and takes the body
  size. This is the public page only; in the signed-in app the scale above applies.

- **A public page stays paper, and its sections are told apart by a hairline.** A long marketing page read by
  scrolling needs its sections separated, and the way to do that here is a 1px `--pc-border` rule between them,
  not a colour behind them. Colour-blocked bands in the soft fruit tokens were built and taken out again: the
  logo and the food photography are what carry colour on this page, and a tinted section competed with both and
  read as pastel. So every section sits on `--pc-bg`, cards stay `--pc-surface`, and the rule between sections
  is drawn by the page, once, rather than by each section. A section that renders nothing draws no rule — the
  catalogue sections render no content at all where a deployment publishes no plans, and an empty host with a
  top border is a stray line across the page.
  If a band is ever reconsidered, the measurement that went with it is worth keeping: against all four soft
  tokens in both themes, `--pc-text` clears 11.08:1 and `--pc-text-muted` 5.57:1, while `--pc-text-faint` falls
  to 3.37–4.10:1 on every dark tint and fails AA.

A public page's data sections answer to the same states as any other, with one deliberate exception, written
down here so it reads as a decision rather than an omission: **the pricing section renders nothing at all when
the catalogue is empty.** A deployment that publishes no plans and a gateway that cannot be reached are the
same thing to a visitor — there is no pricing to show — and a marketing page that showed a visitor an error
about a catalogue would be telling them something they can neither use nor act on. The failure is the
operator's to see, not the reader's.

## Composing a page

### The frame

Every page, in both halves, sits in one frame: `SiteFrameComponent` (`src/app/core/frame/`), the layout route of
each half's table with `data: { half: 'public' | 'app' }`. From the top it draws a "Skip to content" link, the
site header (the "Pantry"/"Cooks" wordmark, the sections that exist, the account), the page in the one `<main>`,
and the site footer. The mockups' layout: one centred column that the header, the page and the footer share, so
the wordmark, the page title and the footer all start from the same left edge on every page.

- **The column is the frame's.** `--pc-frame-width`: `--pc-page-width-standard` (`80rem`), or
  `--pc-page-width-wide` (`90rem`) when the page is wide, and the header and footer widen with it. It is centred in
  the window, with `--pc-page-gutter` at its sides: `--pc-space-8`, dropping to `--pc-space-4` at `40rem` and
  narrower. The widths include the gutter.
- **In the app, `<main>` is the page frame.** It pads the page with the gutter, `--pc-page-top` above (the space
  under the header) and `--pc-page-bottom` below. A routed page does not set `padding`, `margin`, `width` or
  `max-width` on its `:host`; one that does puts a second gutter inside the first.
- **A route picks its width.** `data: { pageWidth: 'reading' | 'standard' | 'wide' }`, standard by saying nothing.
  `reading` (`52rem`) is one column of prose or one short form — the account pages, an ingredient; `wide` lays tools
  or columns side by side. The deepest matched route that names one wins, and a value that is not one of the three
  is ignored. There is no fourth step and no per-page number. A reading page is a narrower column **against the same
  left edge**, never centred on its own, so its title still sits under the wordmark.
- **The frame stacks the page.** A routed page's top-level blocks — its head, toolbar, list, form — are one grid,
  `--pc-page-stack` (`--pc-space-6`) apart, and the page head's own margin is zeroed inside it so the two never
  add up. A page that lays itself out (a board, a detail page's columns) does so inside one of those blocks.
- **The frame sets an area's tone.** `data: { tone }` on the route becomes `data-pc-tone` on `<main>`; nothing else
  sets it ("Warmth inside the app").
- **The account in the header is the browser's to say.** The server knows nothing about a visitor, so a public page
  is rendered with "Sign in" and the browser asks the gateway who is there once the page has rendered. In the app
  nothing shows until the answer is in, and the sign-in and sign-up pages do not offer sign-in again.
- **The two halves are one app at two base hrefs.** A link to the other half is a plain `href` and a full load; a
  link within the half is a `routerLink`. "Skip to content" moves focus rather than following `#main`, which under
  `/app/` would reload the app.
- **A page may still be a container.** `container:` on a `:host` is the page measuring the space the frame gave it.
- **On paper the frame is nothing.** Under `@media print` the header, footer and skip link go, and `<main>` gives up
  its padding and width, so a page's print rules lay out the content and nothing else.

#### A full-screen flow

Cook mode (RP.2.3) is the whole screen: a route that declares `data: { frame: 'focus' }` gets no header, footer or
skip link, in either half, and its `data: { tone }` is set on `<main>` in the public half too, so cook mode is tomato
wherever it is served from. The page brings its own way back (`a[pcBackLink]`) and frames itself from the public tokens.

#### An account door

Signing in, signing up, a forgotten or reset password and a confirmed address are the doors into the account, and
the frame draws them differently: a route that declares `data: { door: 'sign-in' | 'sign-up' | 'password' |
'confirm' }` gets no header, footer or skip link. The page sits in one column (`27rem`) under the logo, which links
home with a full load, beside a food photograph with a line of the product's voice over it on `--pc-scrim`. From
`56rem` the photograph fills the left of the window and stays put while the column scrolls; narrower, it is a
`13rem` band above the column, with the headline and without the line under it.

- **The door names the photograph** (`core/frame/door-photos.ts`), each a 2:3 portrait in AVIF, WebP and JPEG at
  three widths, shared with PantryPress (`public/images/food/PROVENANCE.md`). It is decoration: `alt=""`, in a
  labelled `aside` after `main`, holding no control, so the form is what a screen reader and a keyboard meet first.
- **The page is still a page.** It opens with `pc-page-head` and its form sits straight in the column, with no card:
  the one action full width (`fullWidth`), a lone link at a target's height, and the way to another door under a
  hairline last. The pages share that rhythm through `features/account/_account-door.scss`.
- **The router outlet never moves**, so going from a door to any other page keeps the page and brings the header
  back. A door is the signed-in half's only; a public route that names one is ignored.

`scripts/check-page-contract.mjs` runs first in `npm test`. Its `frame` rule follows every route of
`app.routes.app.ts` to its component's stylesheet and fails when a `:host` rule sets `padding`, `margin`, `width`
or `max-width`; the frame itself is the one file the `tone` rule exempts. The public pages have their own rule
("The public page"). The rest of what it holds a page to is under "What the build checks".

### On a phone

A phone is not the main way PantryCooks is used, but everything a cook does at a desk must still be possible on one.

- **At `40rem` and narrower the frame tightens.** The gutter drops to `--pc-space-4`, `--pc-page-top` to
  `--pc-space-5`, `--pc-page-bottom` to `--pc-space-10`, the header to `3.5rem` (`--pc-topbar-height`), and a
  sheet's inside edge (`--pc-card-padding`, read by `pc-card`, `pc-topic-card` and `pc-dialog`) to `--pc-space-4`.
  Cards nest in flows and forms, and the wider edge was being paid twice. The header shows the account's avatar
  without the name. A dialog keeps a `--pc-space-3` margin and is held to the dynamic viewport height, and a toast
  spans the screen less a margin.
- **A page does not add phone rules of its own** for the gutter, the header or a card's padding. A page that does
  not fit a phone usually has a row that should wrap, or a fixed width that should be a measure. Check it at 393px
  wide for sideways scrolling before reaching for a media query.

### The public page

The public pages (home, recipe, search, and the article, hub, profile and collection pages to come) are rendered
on the server and read by people who have not signed in. They sit in the same frame and header as the app, but
`<main>` frames nothing there: **each section frames itself**, so a band — a hero, a seasonal strip — can run the
full width of the window behind its own column.

- **A section's frame comes from the public tokens and nothing else:** `--pc-public-gutter` at its sides,
  `--pc-page-top` and `--pc-page-bottom` above and below the page (`--pc-public-section-space` between sections),
  and one of three widths — `--pc-public-width-narrow` (one centred column), `--pc-public-width` (a section) or
  `--pc-public-width-wide`. A document read as prose frames itself at `--pc-measure-prose`. The public gutter and
  widths **are** the app's, under public names, so a visitor crossing from search to sign-in sees the wordmark,
  the title and the content stay where they were. A section's `:host` sets no padding, margin or width.
- **A section is a stack.** Its blocks sit `--pc-page-stack` apart in a grid, as a signed-in page's do, with the
  page head's margin zeroed inside it.
- **One headline per page**: the page's `pc-page-head`, or the hero's `h1`. Every section starts at `h2`.
- **The hero** is the only part of a public page that may size its own parts with literal lengths.

**What a public page takes from the library**, exactly as a signed-in page does: every button is `pcButton` (on a
`<button>` or an `<a>`); a surface is `pc-card`; a list of cards is `ul[pcCardGrid]`; a field is `pc-field`; colour,
type, space, radius, shadow and motion are tokens. Every part rule in "What the build checks" applies to the public
pages unchanged.

The typography and colour rules for a public page are under "Content hierarchy".

### The page head

A page has one `h1`, and `PcPageHeadComponent` prints it; the site frame prints none — the wordmark in its header is a link, not a heading. From the top: the breadcrumb, the title, badges, a lede of a sentence or two, and the one primary action. Any of the four around the title may be absent, and an absent one takes no room.

- **The breadcrumb is one link, to the page this one sits under**, drawn with `pcBackLink` on the page's own `<a>` in the head's breadcrumb slot. The rule, which replaced twelve wordings:
  - A page has a breadcrumb only if it sits under another page. Brand settings, Workspace settings and the AI allowance page sit under nothing and have none.
  - It is one link, to the parent in the route tree — not to wherever the cook happened to come from, which a link cannot know.
  - Its text is the parent's route `title`, exactly: "DAM", "Prompt Library", "Brand library", "Brand settings", "Guide history", "Workspace settings". Never "Back to…", and no typed arrow: `pcBackLink` draws one and hides it from a screen reader.
  - It is there in every state. A page that could not find its record still knows what it sits under, so not-found and failed-to-load keep the link and need no "Back to the library" button of their own.
  - Where the page it sits under is itself the record that could not be found — the kitchen view of a recipe that is gone — the link goes one further up, to the nearest page that exists.
- **The title is the route's name, or the record's.** A page about one record prints that record's own title; every other page prints its route's `title` through `injectRouteTitle()`, so the tab and the page cannot disagree. A page whose state changes what it is — not found, removed — changes the head's `heading` rather than printing a second heading somewhere else.
- **Focus goes to the title when the page replaces what was being acted on.** `focusHeading()`; the ring shows on `:focus`, because script focus after a pointer click is not keyboard focus to a browser.
- **On paper a head is its words.** Under `@media print` the head leaves off the record's picture, the tool's tile, the breadcrumb and the actions, and gives the title back the full width, so a page that prints — the recipe page, the kitchen view — prints its title, badges and lede and nothing that only works on a screen.
- **A page head carries `--pc-space-6` beneath it.** A page laid out as a grid, whose gap is already that space, zeroes the margin.

### A grid of cards

A library is a list, and `PcCardGridComponent` lays that list out: `pcCardGrid` on the page's own `<ul>`, one `<li>` per card. It fits as many columns as the frame allows and drops to one at a narrow width or high zoom, because the floor is `min(16rem, 100%)` and never wider than its container. It fills rather than fits, so a library with two things in it shows two card-sized cards. Raise `minColumn` for cards that need more room to be read; do not set a column count.

`flow="masonry"` lets each card keep its own height. A grid's rows are as tall as the tallest card in them,
which is right for a library of like things — a row of pictures, a row of figures — and wrong for a set of
topics that are each as long as they need to be, where it strands a short card in a gap. Masonry lays the same
list out in as many columns as fit and lets each card end where it ends. It is columns, so the eye reads down
one before it reads across, while the DOM order — which the Tab key and a screen reader follow — is unchanged.
Use it where the cards are independent of one another and their order is a ranking rather than a sequence read
in turn: the dashboard's topics, and the Workflows hub's goals — a catalogue of things to start, where one card
carrying a notice would otherwise stretch its whole row. A library of cards stays a grid, because a cook
scanning a shelf of pictures reads along the rows.

### A board: a library in columns

Some libraries are sorted before they are listed: every thing in them is in exactly one of a few named, ordered states, and the page is about moving things between those. That is still a library — the same head, the same toolbar, the same list shell — whose list is laid out by `[pcBoard]` instead of `ul[pcCardGrid]`. It is not a fourth shape.

- **`[pcBoard]`** goes on the page's own element and sets its `pc-board-column` children side by side in the order they are written. Columns that do not fit move below, four across to two by two to one, so the page never scrolls sideways; `minColumn` (default `15rem`) widens the floor. A route that holds a board asks for `pageWidth: 'wide'`.
- **`pc-board-column`** is a region named by its `heading`. `count` is the number of things in the column including any not yet loaded, shown as a figure and read with `countLabel`'s noun ("3 cards"). The default slot takes the feature's own `<ul>`, one `<li>` per card; `[pcBoardColumnFooter]` takes "Load more". `busy` sets `aria-busy` while the column is read or changed.
- **The card in a column** is a `pc-card` holding an `article`: the title as the link at the heading level below the column's, state as `pc-status-pill` then kind as `pc-badge`, measured and dated values as `dl[pcFacts]` with `layout="inline"`, and its actions last in `.pc-actions`. A card whose state _is_ the column it sits in — My Week's, where Waiting is the column and not a property of the card — carries no pill for it; a pill that repeats the heading above it is noise. It is not a `pc-media-card`, whose picture panel is for a library shown by its pictures.
- **Moving is the feature's, and has two paths.** A pointer drag, with whatever the feature uses for it, and a control on every card that does the same thing from the keyboard: it names the column and the place. The second is the complete path and the first is a shortcut for it; a move that can only be dragged is a defect (SC 2.5.7). Every move is announced in a polite live region, in words: what moved, where to, and whether it was kept.
- **A line in a form moves the same two ways, on one handle.** An ingredient line or a method step is moved by a `⠿` handle at the start of its line (a ghost `pcButton`, `cdkDragHandle`): dragged by the pointer, or, while it has focus, moved by Up and Down one place and by Home and End to the top or the bottom of its group. Up from the top of a group goes to the end of the one above, and Down from the bottom to the start of the one below, as a drag between groups does. The handle is named for the line it moves ("Move step 2"), described once for every handle by a visually hidden sentence saying how, and keeps focus as its line moves; each move is said in the editor's polite live region, and a key at either end says "Already at the top." No up and down buttons beside it. `RecipeIngredientEditorComponent` and `RecipeInstructionsSectionComponent` are the references.
- **A column that is empty says why,** in a sentence the feature projects: nothing here yet, or nothing matches the filters. The heading and a count of zero stay.
- **Loading is the board arriving.** The page projects `[pcListShellLoading]` into its list shell: the same `[pcBoard]` with every column under its real name, no count (no number is claimed before the server gives one), and a few skeleton cards in each — uneven, so it reads as work in columns rather than a table. Each is a `pc-card` holding `pc-skeleton` lines. The shell hides the projection from a screen reader (the page may mark it too); it says "Loading…" once and keeps the body busy, and the columns are named to a screen reader when they are real. A board with more than one view draws the view it is in, and a column named after something the server decides is named without it: My Week's Days view loads as Monday to Sunday, not dated, and compact's This week holds a skeleton row per day.
- **An empty board is drawn; an empty column is a quiet line.** The first use is `pc-empty-state` with the `board` drawing and the first action (My Week's, a week of tasks, is `calendar`), and a filter that matches nothing is the compact `search` one. A column with nothing in it keeps its heading, its count of zero and its list to drop onto, with one muted sentence saying why — "Nothing here yet.", or that nothing here matches the filters — never an empty state of its own. A named part of a column, such as one of My Week's days, does the same, and says it once: the line, with no totals line above it that says the same thing again.
- **No card is featured.** Every card on a board is one of many in its column, so none takes `featured`; the one featured card a page may have belongs on a page of topics, not in a column.
- **The order and the rules are the server's.** A board shows the order it was given and asks for a move; it does not decide which moves are allowed or where a card ends up. When the answer is "no" the card goes back and the page says so.

`ContentBoardComponent` is the reference.

### A card for one thing in a library

`PcMediaCardComponent` is one thing shown by its picture. The picture is the feature's own component, projected, because the feature authorises and loads it; where there is none a drawn panel holds the same 4:3 shape, so a row of cards stays even. Hovering or focusing the title leans the picture in a little inside its rounded frame — the card answers its link without becoming one — and under reduced motion it stays still. The title is the link and the card is not: one link named by the title is what a screen reader should find. Facts go inline under the badges, and an action that does not open the thing goes last.

What goes in each slot is the same on every library, so a cook who has read one card can read them all:

- **Picture** — the thing itself, when the list response carries one and the feature can load it by id. Where there is none the card takes the panel (AU.2.6): a faint gingham on `--pc-tone-panel` with the kind's `pc-illustration` at 5rem in `--pc-tone-panel-ink` — the tool's tint and colour on a toned page, the neutral subtle surface and muted ink on an untoned one, never the action colour. Name the drawing with `illustration` (`picture`, `recipe`, `prompt`, `brand`, or any other in the set). The four glyphs a library passed before the set existed still work and draw theirs — `▣` a picture, `⌘` a recipe, `❝` a prompt, `◆` a brand example — and any other glyph shows as text; a library moves from its glyph to the name when its own empty state is drawn. The panel is decoration, hidden from a screen reader. A card never borrows a picture from something related to stand in for its own. A picture still on its way shows the panel too (AU.6.1): the feature marks its projected element `data-pc-picture-pending` until the bytes are in hand, and the card keeps that element laid out but unseen under the panel — a loader watching for the card to near the screen needs a box to watch — so a library of pictures arriving reads as designed panels rather than grey boxes. The card announces nothing per picture; the list loading around it already has, so DAM's thumbnail takes `[announce]="false"` on a card and says "Loading this picture…" only where a picture stands alone. A picture that cannot be shown is a fault, said on the card with a notice, and is never hidden under the panel.
- **Title** — the thing's own name, as the link to its page. Nothing else on the card is a link to that page.
- **Description** — the cook's own words about it, or the start of it: a recipe's description, the opening of a prompt. One run of plain text; line breaks are kept where the whole thing is shown, not here. End it with an ellipsis only when the text really is cut. A thing with no words of its own has no description, not a placeholder.
- **Badges** — what state it is in, then what kind of thing it is. State is a `pc-status-pill`, because a state has a tone and a glyph (Draft, Approved, "Ingredients need review", "Text ready"); kind is a `pc-badge` (channel, document type, source). State comes first. What a model made takes `pc-generated-label` in the badges slot in place of a kind badge ("Made by AI" for a picture), never a badge of the page's own; Pictures does this, on the card and in the picture page's head. A fact with a number or a date in it is not a badge.
- **Facts** — what is measured or dated: file and size, version, tags, when it was updated. `dl[pcFacts]` with `layout="inline"`, a handful at most, and a fact with nothing to say is left out rather than shown empty. Tags are one fact, comma-separated.
- **Actions** — `[pcMediaCardActions]`, for the rare thing that can be done from the list without opening the card: the Prompt Library's Preview. Small, secondary, and named for its card (`aria-label="Preview Chili hero"`) since every card has one. Editing, deleting and anything that needs the whole record belong on the thing's own page.

### Choosing between options

`PcOptionCardComponent` is one choice among several that the cook compares before picking one — a studio's
concepts, a post's variants (AU.3.2, APP-007). The cards sit in `ul[pcCardGrid]` (raise `minColumn` to about
`18rem`) and are read across, not down:

- **The name**, in a real heading at `headingLevel`; the card is an `article` named by it.
- **Up to three key facts as tags**, which the feature picks for comparing ("Time · 30 min", "Skill ·
  Weeknight"). Each is a term-and-value pair, so it is read as one. A fourth fact or more moves into the disclosure
  rather than being dropped: nothing on an option is cut without a way to read it.
- **One sentence** about it, then whatever must always be seen — a caution about this option goes in the default
  slot and is never put behind the disclosure.
- **The rest on request**, in a native `<details>` (`[pcOptionCardDetail]`, its summary `detailLabel` named with the
  option's name too): the
  assumptions, the full ingredient list. A list of sentences is a list there, not a comma-joined line.
- **One button** that says what choosing does (`chooseLabel`, "Choose this concept"), named with the option's
  name as well so a grid of them never offers three identical buttons. It emits `chosen`; what happens is the
  feature's.

The chosen card says so three ways: a 2px edge in the action colour (`--pc-primary-text`, a picked choice tile's
edge colour), a ✓, and "Chosen" beside the name. Its button then reads "Chosen" at full strength — not faded like an
unavailable button — stays focusable with `aria-disabled`, and does nothing, so focus is not moved at the moment
the cook acted; the feature says what happens next in its own place. Which card is chosen is the feature's
state, one at a time. It takes no tone: selection is a state, not the tool.

**An option card or a choice group.** If picking it is a value a Save submits, it is a field, and a field's tiles
are `PcChoiceGroupComponent`: short options, arrow keys between them, its label and error owned by the
`pc-field` or `pc-form-section` around it. If picking it is an action that happens now — start a draft from this
concept, take this variant — it is an option card. An option card is never a form control: it has no value, no
radio and no arrow keys between cards.

### A card for one topic on a detail page

`PcTopicCardComponent` is a `pc-card` with a heading that names its region, a body held to `--pc-measure-prose`, and its actions underneath. The heading can take focus by script and is never a tab stop (`focusHeading()`), for a card that has just replaced the one the cook was working in. Its ring shows only on `:focus-visible`: a flow moves focus there on every step, and after a click on Continue a ring round the step's title reads as something selected; a screen reader still starts there, and a keyboard still shows where it is. A card stretches to the frame; a paragraph that did too would be unreadable, so the measure is the default and `wide` is the exception, for a table or a preview. A table wider than a phone scrolls inside its own focusable `role="region"`, and that region is `position: relative`: a column header hidden for sight (`.pc-sr-only`) is absolutely positioned, and in a region nobody positioned it escapes the scroll and widens the page — AU.0's picture page was 550px at a 375px viewport for exactly this. `pc-list-shell`'s own region does the same. Its heading is a step below the page title, at `--pc-font-size-xl`.

### Facts

Term-and-value pairs are a `<dl>` with `pcFacts`, one `<div pcFact label="…">` per pair. `stacked` on a page about the thing, where a value may run to a paragraph; `inline` on a card, where there are a few short ones; `across` for a strip of a few short figures a page is read by first — a recipe's yield and times under its head — each a small term over a bold value, side by side and wrapping. A value that is the cook's own words takes `prose` and keeps its line breaks.

### Search and filters in a toolbar

A library's toolbar holds `pc-search-field` and `pc-select-field`, each around the page's own native control. Their labels are announced and not shown: the placeholder, the first option and the toolbar's place on the page already say what each is, and four visible labels above a row of four small controls is noise. That is a property of a toolbar, not a licence — a field in a form still shows its label through `PcFieldComponent`. The one exception in a form is a field its place already names: a recipe's method step, whose number stands in a gutter beside it, takes `labelHidden`, so "Step 3" is still its accessible name and its error and required state are wired as for any field. The control itself is drawn the same in both places — edge, fill, focus ring and a select's drawn caret come from one library sheet, `native-control.css`, that `pc-field` and both toolbar fields load — so only the size differs: 40px in a toolbar, a form field's own height in a form.

### The steps of a flow

`PcStepperComponent` lists a flow's steps in order and says where the cook is. Each row is the step's name with its state under it in a word — "Not started", "You are here", "Done", "Skipped" — beside a glyph (○ ● ✓ ↷), and the current row is bordered, filled and carries `aria-current="step"`. The word is what a screen reader hears; the glyph is hidden from it. A step the flow marks `selectable` is a button named “Go to” the step, emitting `stepSelected` with its id; the current step never is, and the stepper moves nothing itself. The border, the fill and the done glyph are the tool's tone, so a toned flow's steps take its colour; the flow's own `pc-progress` matches with `tone="tool"`, which a meter that is not the flow's progress never takes.

It is a read-out. A row is not a link and takes no click: a flow moves by its own Back and Continue, which know what has to be saved and what the step still needs, and a stepper that let the cook jump would have to know that too. Use it for a flow whose steps are taken in order. Do not use it as tabs, as page navigation, or as a progress bar — `pc-progress` is the bar, and the two sit together. The consumer owns the `<nav>` it sits in and whether it folds away when the page is narrow.

### Telling the cook what is wrong

A form says what is wrong in two places, and they are one stream of messages: the field's own line, and an optional summary that gathers them. `FormValidator` (`src/app/core/forms/`) is where they come from, and it is why a message is the same sentence in both.

**One issue shape.** A `FormIssue` is `{ path, severity, code, message, source }`. `path` is the server's own key (`title`, `ingredientGroups[0].ingredients[2].quantity`), so a refused save lands on the field it names with no translation table. A client rule and a server refusal produce the same shape, and a field never asks which it was.

**Three severities, one of which blocks.** An `error` stops a save; a `warning` and an `info` never do. A warning says something the cook may want to know — a total that disagrees with its parts, an unusually large batch — and leaves the decision to them. Only a _client_ error blocks: the server stays the authority, so a client rule that passes proves nothing and a refusal is shown whatever the client thought. Rules are conveniences that answer sooner or say something the server does not; do not mirror a server validator into them, since two copies of a rule drift.

**When a message shows.** A warning shows as soon as it is true, because live help is its whole point. A client error shows after the cook tries to save or leaves that field, so a blank form is not shouted at before anyone has typed. A server error shows until the cook changes that field.

**The parts.**

- `PcFieldComponent` takes `error` and `warning`. An error is a disc and `role="alert"`, marks the control `aria-invalid`, and is described to it; a warning is a triangle, is announced as "Heads up:", is described to the control, and never marks it invalid. The two differ in shape and not only in hue, and neither relies on colour alone.
- `PcFormSectionComponent`'s `problem` is still the server's word about a whole part.
- `PcValidationSummaryComponent` gathers the visible issues as a plain bulleted list with no heading: errors first, then advice, which says so in a word and is not announced, so a form with only advice still reads as one that can be saved. Each line is a button, and the form — which alone knows where its fields are — selects the tab, scrolls and focuses. A form that has just refused a save either calls `focus()` on the summary or, as the recipe editor does, reveals the first field itself; a form whose save banner is already a live region sets `announce` to false so one refusal is not read out twice. A summary is optional: a form that already shows each message at its field and holds Save back may not need one, and drawing it above the form on a blur moves the page under the cook. The recipe editor keeps its summary switched off (`SHOW_VALIDATION_SUMMARY` in `recipe-editor.component.ts`); switched on, it lists only errors, since a warning appears and goes while the cook types and stays beside its own field. Brand settings shows one **below its Save**, which it holds back while a rule fails: a long, single-column form whose problems can be screens apart. That list names every rule holding Save back whether or not its field shows it yet — a field waits for the cook to leave it, and a disabled Save with nothing on screen to explain it is a dead end — and then whatever the server last refused. A refusal goes from the field and the list the moment the cook changes that field. Being under the button, the list grows below it rather than pushing the form down.

The summary is presentation only. Which issues exist, what each is called and what selecting one does are the form's, which is also why it takes `labelOf` rather than reading labels from anywhere.

### A chip or a select

A filter in a toolbar is one of two controls, and what decides is how many answers it has and where they come from.

**A chip** (`button[pcChip]` in a `[pcChipGroup]`) is for a filter with a few fixed answers that the cook should see all at once: a recipe's status, "Mine", Active or Archived. Every answer is on screen, the ones in force are visibly on, and changing one is a single press. A chip says it is on with `aria-pressed`, a border, a fill and a heavier label, so the state is never colour alone. The group is named by its `label`, which is announced and not shown, for the same reason a toolbar field's is. Whether one chip may be on or several is the page's rule: the chip takes `pressed` and leaves `(click)` to the page.

**A select** (`pc-select-field`) is for everything else: a filter with more answers than fit in a row, answers read from the server (channels), a filter where "any" is the usual state, and every sort. A row of twelve chips is a wall, and a chip for a channel that has not loaded yet is a control that appears late.

Chips are not tabs, not a choice in a form (`PcChoiceGroupComponent`) and not a badge that can be clicked. A chip never navigates and never removes itself.

### A filters panel

A library whose filters are more than a toolbar holds — a search with its ingredients in and out, and the facets that join them — puts them in **`pc-filter-panel`**, beside its results. Each filter is a **`pc-filter-group`**: a `<fieldset>` named by its legend ("Ingredients", "Total time"), so a screen reader hears the group before each control in it, ruled off from the group before. What goes in a group is the library's other parts: `pc-token-chip` for what is on, `[pcChipGroup]` for a few fixed answers, `pc-field` around a field, `pcButton`s. The results — the `pc-list-shell` and its grid — are projected with `[pcFilterPanelResults]`, and an optional `[pcFilterPanelActions]` corner holds "Clear all", shown only while something is on.

**Two layouts by the panel's own width**, not the window's: where it is wide (52rem), a column at the results' left, always open, under its own heading; where it is narrow, a native `<details>` above the results, folded until the cook opens it, its summary the panel's name and what is on ("Filters, 2 on"), so a phone shows recipes first. The disclosure is the browser's, so it opens with JavaScript off; the wide column shows through `::details-content` before script opens it, so nothing moves when script arrives. The toolbar keeps the search box and the order: the panel is for what narrows the results, not for what the cook searched.

**A filter is a form control, so the panel works with JavaScript off.** Each group is one of two shapes, and which it
is comes from the server: a filter whose answers *stack* — the diets a recipe must suit, the allergens to leave out —
is a column of `pc-checkbox`es, each carrying its filter's `name`, its own `value` and the count the server worked out
for it; a filter that answers *one* question — a time band, a cuisine, a difficulty — is a native `<select>` in
`pc-select-field`, its first option the "any" answer ("Any cuisine") and each other option carrying its count in its
words. The panel is a plain `GET` form with the rest of the search as hidden fields and one "Apply filters" button, so
it narrows the results with no script at all; with script, changing any control narrows them at once and the button is
the same search again. What is on also shows above the results as `pc-token-chip`s, each removable.

**Every count is the server's.** A page never adds one up, and never hides a 0: a value that would give nothing says
so, which is how a cook learns the filter is not worth picking. The number of recipes a filter would give is worked
out with every *other* filter in force and that filter's own answer set aside, so the figure beside a value a cook has
not picked is what picking it would give.

A feature draws no filters column, sidebar or filter disclosure of its own: the page contract's `filter-panel` rule fails one. The search page is the reference.

### A menu select or a select

A native `<select>` is the right control for a field in a form and a filter in a toolbar (`pc-field`, `pc-select-field`): it is accessible everywhere, and on a phone it opens the system picker. Its open list is the operating system's, though, so its hover and selected rows come out in the OS's blue in both themes and no stylesheet can change them.

`pc-menu-select` is for a choice that sits on a surface the cook looks at all day and whose open list should read as part of the product — the household switcher the site header will carry. It is drawn like the library's native controls (edge, fill, hover edge, focus ring, a caret that turns over) and opens a card of rows that hover and select in the sheet's own tokens; the chosen row has a fill, a heavier label and a ✓, so it is never told by colour alone. What the menu does rather than chooses ("Create a household…") is an `actions` entry below a divider, not an option. It is controlled — the page owns `value` — and a feature draws no listbox, popup menu or dropdown of its own.

`pc-overflow-menu` is for the extras of a card that are optional and not its point — a brief to attach to a step, the settings of a run — behind one three-dot button in the card's top-right corner, placed by `pc-topic-card`'s `[pcTopicCardMenu]` slot. A step asks everyone the same few things and puts anything else here, so the page holds what it asks and nothing that has to be marked optional; an extra that has been used shows on the page (a brief that is attached is a line with Change and Remove), so it is never something hidden in a drawer and forgotten. Each item does something — usually opens a `pc-drawer` — rather than choosing a value, which is `pc-menu-select`'s. The button is named by its `label` because three dots say nothing, and the menu returns focus to it before it says which item was picked, so a drawer the item opens gives focus back there. It draws nothing when it has no items, and a feature draws no ellipsis button or popup of its own.

### A sheet to read down

A recipe's ingredients and method are read down the page, a line at a time, so they sit on a **sheet** (`pc-sheet`): raised paper, like an index card pinned to the page. It is `--pc-surface-subtle` with a chunky 2px outline in `--pc-border-strong`, a hard un-blurred edge under it, rounded corners, a margin rule down the left and a few punched holes in it, like a page from a ring binder drawn for a picture book — warm paper in the light theme and a slightly lifted charcoal in the dark one, which stays neutral, so the same tokens carry both. A **ruled list** (`ul[pcRuledList]`, `ol[pcRuledList]`) puts a dashed rule under each row, under its last line when it wraps; a plain list gets a round dot in the tool's colour and an ordered one a numbered bubble in the tool's soft fill, both from `--pc-tone*`, so they follow the route's tone and both themes. A row that carries its own number — `<li value="7">` — shows that number rather than the list's count, so a method split under headings numbers 1 to n across every group as the server worked it out; give the `<ol>` the matching `start` (RP.1.10). `pc-recipe-sheet` adds the part labels (a rounded tag in the tool's colours), a highlighter stroke under a group's title and a sticky note for the recipe's notes. It is playful and no more: no torn edge, texture or handwriting, because the product is a food blog with a working tool underneath and anything further is decoration the cook reads past on every recipe. A literal notepad was considered and left out — the dark theme cannot hold warm paper, and ruled lines drawn at a fixed pitch cut through every row that wraps.

The recipe's two lists have one home in the product: `pc-recipe-sheet` (`src/app/shared/recipe-sheet/`), which the Quick Recipe review and the "Create a recipe" workflow's draft preview both use. It takes a small view model — groups of lines, each with its text, an optional note, an optional duration, an Optional badge, a unit warning and a flag for a line that still carries the model's own question — and a page maps its own draft with `ingredientSheetGroups` and `stepSheetGroups`, so what is shown is the same everywhere and a line is never rewritten. It lays the two lists side by side or stacked by its own width, not the window's. It **shows**: a page where each line is edited in place (the full draft review, the recipe editor) is a form and does not use it, and the Kitchen View, which ticks ingredients off, numbers steps through its sections and prints, keeps its own list.

### The two shapes: a library and a detail page

Most pages are one of two things, and DAM is the reference for both. Build a new one from the same parts in the same order rather than from a feature stylesheet.

**A library** lists many things of one kind (`DamLibraryComponent`):

1. `pc-page-head` — the library's name, a lede saying what is kept here, and the one primary action (add, upload, new). It is in the head and not beside the list, so a list that failed to load never takes it away.
2. `pc-toolbar` — `pc-search-field` in the search slot; in the filters slot a `[pcChipGroup]` for a filter with a few fixed answers and a `pc-select-field` for each of the rest ("A chip or a select"); the sort and "Clear filters" in the actions slot.
3. A `pc-notice` under the toolbar when a filter's own data could not be loaded, so the list is still shown.
4. `pc-list-shell` — it owns loading, error and empty; `pc-empty-state` distinguishes "nothing here yet" from "nothing matches these filters".
5. `ul[pcCardGrid]` of `pc-media-card` — the picture projected by the feature or the panel in its place, the title as the link, state and kind in the badges slot, and `dl[pcFacts]` with `layout="inline"` ("A card for one thing in a library" says what goes in each slot). Raise `minColumn` where the card's main content is text, as the Prompt Library does.
6. The pager in the list shell's pagination slot: a result summary in a polite live region and "Load more", which moves focus to the first new card's title. Pages are appended, never replaced: there is no Previous, Next or page number. A later page that fails keeps the cards and says so in a `pc-notice` beside the button; a first page that fails after cards were on screen may keep them too, with a notice that they are from a moment ago and no "Load more" until the search in force has answered.

The four libraries are the references: `DamLibraryComponent` for cards with pictures, `RecipeLibraryComponent` for chips, `BrandLibraryComponent` for chips beside selects and the kept-cards notice, and `PromptLibraryComponent` for a card action that opens a drawer. A library opens a card's own page from its title; a preview beside the grid is the exception, and where there is one it is a drawer (`PromptPreviewComponent`), never a dialog, so the grid, its filters and the cook's place in it stay in view.

**A detail page** is about one thing (`DamAssetDetailComponent`):

1. `pc-page-head` — a `pcBackLink` breadcrumb to the page it sits under, the thing's own name as the title, and its badges: state as `pc-status-pill` first, then kind as `pc-badge`, the order a card in the library gives them. One head for every state: not found and removed change the heading, they do not add a second one.
2. One fixed place for messages, directly under the head: a `pc-notice` that is always in the DOM (`quiet` until it has something to say) for what the page just did, then any problem, then what this person may not change here. A message about one card's own content — a list that could not load, a note on who may use an action — stays in that card.
3. A column of `pc-topic-card`, one per topic, each with its actions underneath: what it is, about it (`dl[pcFacts]`, stacked), where it came from, then anything tabular with `wide`. Every topic is on the page at once. Tabs are not used to file a record's topics: the Brand example page had four and now has four cards, and what was "switch to the Text tab" brings the text card into view.
4. An action sits at the bottom of the card it acts on, not in the head: "Replace file" under Versions, "Download" under what is being downloaded. The head's action slot is for a way out of the page, as Brand settings uses it.
5. The action that takes the thing away — remove, put on the shelf — is last, in a topic card of its own that says what it does before the button.
6. Editing the record happens in a drawer opened from the card it edits, and focus returns to that button ("Inline, a drawer or a dialog").

`DamAssetDetailComponent`, `PromptDetailComponent` and `BrandSourceDetailComponent` are the references.

**A settings page** is a detail page whose main topic is a form. It takes the same head and the same fixed place for messages, and then:

- **The form is one card, and stays one.** A form that one Save writes is a `pc-card` holding the legend, its `PcFormSectionComponent` sections and its Save, exactly as "The shape of a form" describes. It is not split into a topic card per section: a topic card names a region the cook reads, a form section names a part of one thing they submit, and a Save that sat under six cards would not say which of them it writes.
- **A topic card does not replace a form section.** A settings form's card is a plain `pc-card`: giving it a topic card's heading as well as its sections' would name one thing twice. The one place a topic card holds form sections is a step of a flow, where the card is named for the step and the sections are the parts of it ("The third shape: a flow").
- **Everything around the form is a topic card:** the first-use introduction above it, the link to a sibling page below it (Workspace settings' "Themed days").
- **A form's own save state stays beside its Save.** "Saved", "Unsaved changes" and a refused save are about the form, so they are announced where the cook's hands are. The fixed place under the head is for what is true of the whole page — it could not be loaded, this person may only read it, someone else changed it meanwhile.
- **The guards do not move.** A page with a `canDeactivate` guard or kept-through-errors edits has exactly the guard it had; the shape changes what is drawn, not when the cook is asked.

`BrandSettingsComponent`, `BrandGuideEditorComponent`, `WorkspaceSettingsComponent` and `ThemedDaysComponent` are the references.

**A dashboard** is a detail page about the workspace (`DashboardComponent`). It keeps that shape's head — no
back link, because it is top-level — and its one place for what is true of the whole page (when it was read,
and which day "today" is). The one difference: its topics are many and short, so its `pc-topic-card`s sit in a
`ul[pcCardGrid]` (`minColumn="22rem"`) rather than one column, two or three across on a wide screen and one on a
phone, ordered from what needs the cook now to what is worth a glance.

- **Every number is the server's.** A dashboard shows the counts its read model gives and derives none — no
  total added up in the browser — and draws no chart that does not change a decision.
- **Each topic stands alone.** A topic whose part of the read model could not be read keeps its card and says so
  inside it with a way to try again; the others are untouched. An empty topic says what empty means in its own
  words.
- **Every item opens where it can be dealt with**, by its title: a blocked recipe on its Readiness tab
  (`?area=readiness`), a test issue on Test kitchen (`?area=tests`), a post on its card, a guided workflow at its
  run (which resumes on the step it is on), a task in My Day at itself (`?task=`). An item with nowhere of its own
  to go is listed without a link.
- **A topic that is the reader's own comes first.** Most of a dashboard is the workspace — the same for every
  member — but the work _this_ person was in the middle of and what their own day holds are theirs alone, and they
  are what they came to the page for. Those topics lead, the workspace's follow, and the page says whose a topic is
  in its own words ("Carry on where you left off", "Your day") rather than leaving two members to wonder why their
  dashboards differ.

### The third shape: a flow

A flow takes the cook through a piece of work in order, keeping what they enter as they go. **"Write a recipe" (`src/app/features/submit/flow/`, RP.3.5) is this repository's reference**, and the paragraphs below name the two older shells ported from CreatorPantry (`ContentPipelineShellComponent`, `BrandSetupShellComponent`) that do not exist here; read those as the shape they describe, not as code to find. The recipe flow keeps the stepper a **read-out**, prints its step's legend from the step's own definition, folds the step's help into a disclosure, and moves focus to the card's heading on every change. It has no "pick up where you left off" card: the flow resumes at its first step with everything the cook wrote already in it, and the page head's own status pill says where the recipe stands, so a card saying the same would say it twice. After sending, the review step stays with a notice above it saying a moderator has it.

1. `pc-page-head` — the flow's name, a lede saying what it makes and that it can be left and picked up, and the breadcrumb to the page it sits under. No action: a flow's actions belong to its steps.
2. A polite live region that is always in the DOM, for what a step change or a save just did.
3. Beside each other where there is room, stacked where there is not: the progress, and the step.
   - **The progress** is the flow's own `pc-progress` (`tone="tool"`) over a `pc-stepper` in the flow's own `<nav>`. The stepper says where the cook is. In a workflow run it is also a way to move: a step behind the one on screen, or one ahead that the run has already reached, is a button (`selectable`, `stepSelected`), and the shell goes there by the run’s own commands — Backs to an earlier step, which reopen the steps between, or completions to a later one, kept and checked as Continue does, stopping and saying why at a step that still needs something. A step never reached is not on offer, and the other flows keep a read-out. A flow may fold the stepper into a disclosure at a narrow width ("Step 2 of 4: all steps"), as Brand setup and a workflow run do; `injectFlowNarrow()` (`src/app/shared/workflow-shell/flow-narrow.ts`) is the run's width.
   - **The step** is one `pc-topic-card`, `wide`, headed by the step's name, whose `pc-form-section`s pass `headingLevel` 3 so the document's headings do not repeat a level. In a workflow run, a screen that opens on one question hands the shell that question as its `lead` (`WorkflowStepPort`), and while it asks, the question and its one line head the card in place of the step's name and help — said once, not under a heading that says the same; the stepper keeps the step's name. It holds the help (shown as a line under the heading in a workflow run; a disclosure in the other flows), the legend, the step's `PcFormSectionComponent` sections, then a footer ruled off from them, as a workflow run's is: what the step still needs, the save status where the flow keeps one, Back and Continue (with Skip for now on an optional step), and Save and exit in a second row (the Content Pipeline, Long-form and Brand setup), and anything that throws work away — Start over, Start a new piece — folded under "More options" (the Content Pipeline and Long-form). A workflow run keeps its footer to the moves through the steps — Back quiet (`text`) at the start, Skip for now and Continue at the end — and has no Save and exit: the step saves itself, the save line says the cook can leave and pick up later, and leaving by any route tells the run where they were (`saveAndExit`, from the route’s leave guard). Ending the run is the run’s, not the step’s: one quiet Stop this run under the steps, whose dialog offers Start over too, since starting over is stopping and beginning again. When the step changes, focus goes to the card's heading (`headingId`, or `focusHeading()`), so the new step is announced and reading starts at its top. The title is ringed only for keyboard focus, never after a click.
   - **Continue is never disabled** in a workflow run, the Content Pipeline or Long-form. It is `primary` when the step is ready and `secondary` with `aria-disabled="true"` when it is not; pressed early it stays put, keeps its focus and announces what the step still needs. A disabled button would drop focus and say nothing. What it says is the thing to do, in the words on screen ("Give your recipe a name, so it can be kept."), never the record the server found missing: in a workflow run the step's screen hands the shell its `needs` (`WorkflowStepPort`), which Continue says without asking the server, and then reveals — focus moves to what is missing, marked with its own field error where it is a field.
   - **Loading is drawn, not said.** The flow's own loading state is the frame in `pc-skeleton`s — a line and a block where the steps go, a card of lines and a block where the step goes — `aria-busy`, under one always-present status sentence. A step's own reads do the same, and where a step can start with nothing yet made (the looks, a plan) it is an illustrated first-use `pc-empty-state` with the one action that makes it.
4. **The legend is the shell's.** One sentence about what is optional, printed by the shell above the step's sections from the step's own definition, so no step can forget it and none marks a field optional. A workflow run prints none: whether its step can be passed over is said by "Skip for now" beside Continue, where it can be acted on, and a required step says it is needed only when the cook asks to skip it.
5. **What stands in the way is said above the buttons it is about** — "Pick an idea to carry on" — not after them.
6. Before the first step and after the last, a topic card of its own: "Pick up where you left off" with Continue and Start over, `featured` because it is the only thing on the page; "Setup finished." with the stepper as a summary. Each takes focus on its heading when it replaces the step.
7. A flow keeps its steps, their order, what is saved as the cook goes and how it resumes. The shape changes what is drawn, never when something is written.

**A guided workflow run is drawn by the shared shell, not by its journey.** `WorkflowShellComponent`
(`src/app/shared/workflow-shell/`) is this shape for a server-side workflow run (13A): the progress and stepper, the
step card with its help (or its screen's question) and legend, the save status, Back / Skip for now / Continue (or Finish), and Stop this run under the steps, with Start over
offered in its dialog; leaving by any route keeps the place, so there is no Save and exit. It reads the run and moves it only by the run's own
commands, so the server's current step is the one on screen and there is no step in the address. A journey gives it
a screen per step as `<ng-template pcWorkflowStep="key">` and talks to it only through `WorkflowStepPort` —
registering what it holds and a `flush()` the shell calls before every move; a step with no screen yet links to the
page where it is done. The hosting page prints the `pc-page-head` from the shell's `described` output, with
`workflowLede()` as the lede, because a routed page owns its one heading. `WorkflowRunPageComponent`
(`/:ws/workflows/runs/:runId`) is the reference. The two flows above predate it and keep their own shells until their
journeys move onto it; the Content Pipeline and Long-form draw the run's footer and fold (AU.5.4), so the three read
alike while their steps, saving and addresses stay their own.

A page that is none of the three — the recipe editor, the kitchen view, a studio that is one long form — still takes the frame and the page head, and owes nothing more to these shapes:

- **The recipe editor** is one form under one Save, so its head carries what acts on the whole recipe: the breadcrumb to Recipes, the recipes icon, the recipe's lead picture (its Hero link, described by the asset's stored alt text), the recipe's name, and in the action slot the "Unsaved changes" and "Total time will be recalculated" notes, Print, Kitchen view, Archive and Save. Under the head is a `dl[pcFacts]` `across` strip of the yield and times **as saved** — it moves when a saved recipe arrives (a save, a restore, an apply), never on a keystroke, and Total is the stored total. Everything under that is the form, and "Tabs, anchor navs, and one Save" governs it.
- **A studio that is one form** (Image Studio, the recipe concept studio's brief) keeps that form in one `pc-card` with its legend and sections, as "The shape of a form" has it. Its results — a chosen concept, what the model flagged — are topic cards under the list they belong to.
- **The kitchen view** is a page to cook from and to print. Its head is the recipe's name and description, with the recipes icon and the lead picture as the editor has them; the way back, the controls, the icon and the picture are for the screen only. On paper the head is the title and the description at the sizes the page has always printed them, which is the one place a feature stylesheet reaches into `pc-page-head` (under `@media print`, with `::ng-deep`), because a printed recipe sets its own type.
- **A long draft to review** (the first-draft review) keeps its own sections with a sticky anchor nav: each section's heading is a jump target that has to clear the nav, and each holds cards of its own, so the sections are not topic cards.

### Inline, a drawer or a dialog

Three ways to change something on a detail or settings page, and which one is not a matter of taste.

- **Inline** when the page is the form. Fields the page's own Save writes are on the page, in its form card, and never leave it for a drawer or a dialog. An inline form stays inline.
- **A drawer** when the cook is changing or adding to _the record on screen_ and is better off seeing it while they do: editing a picture's details, logging a use of it, adding a version, replacing an example's file, correcting its text. The drawer has its own Save in its footer and writes on its own.
- **A dialog** when the task does not need the page: a short question with a field or two ("Write with version 3?" and why), picking one thing from a list (a logo), or creating something that does not exist yet (upload a picture, add an example). A yes-or-no with nothing to type is `ConfirmService`, not a dialog.

What a form owes the drawer it sits in:

- **It confirms before it discards.** `closeRequested` and the footer's Cancel go to one handler, which asks through `ConfirmService` when something has been typed and closes at once when nothing has.
- **Its opener is focused before it opens.** The drawer gives focus back to whatever held it at open, and a click does not focus a button in every browser, so the handler that opens the drawer focuses the button first.
- **It finds its own fields from the document.** An open drawer moves its content to `<body>`, so the form's host element no longer contains its inputs: focus an invalid field with `ownerDocument.getElementById(...)`, not `host.querySelector(...)`. A spec finds them from `document.body` for the same reason.
- **Escape that a control inside has used is marked handled.** The drawer ignores an Escape whose default was prevented, so a picker inside the form that keeps Escape for itself calls `preventDefault()` on it.

### A drawer, a dialog or a page

Three surfaces can hold a task, and which one is decided by what the cook needs to see while doing it.

**A page** is where the task is the destination. Use it when the cook would link to it, come back to it or leave it half done; when it is more than one screen of fields or more than one step; or when it needs the full width. A form the page's own Save writes is part of that page and never leaves it.

**A drawer** (`PcDrawerComponent`) holds one task the cook does _about the page while still reading it_: a small edit to the record on screen, a preview of something in a library, a tool run beside the thing it works on. It has its own actions in its footer, and they finish the task. `standard` (`--pc-drawer-width`, `30rem`) for a short form; `wide` (`--pc-drawer-width-wide`, `48rem`) for a comparison or a preview. A drawer never holds a form the page's Save writes, a confirmation, navigation or a multi-step flow, and it is not a way to tidy a busy page. It may open on a choice of _which_ task — the recipe editor's Tools drawer lists its seven tools first — because choosing the task is not a second task; what it may not do is lead from one finished task into another. The "Create a recipe" workflow's recipe concepts are the other reference: they open `wide` beside the brief the moment the request is taken, because comparing them and choosing one is one task, and choosing closes the drawer — drafting the chosen concept is the next task, and it waits on the page, never in the drawer (`RecipeStudioHost.conceptsInDrawer`). So do the findings of "Improve a recipe"'s "Check it over": they open `wide` the moment the review is taken, reading them and picking which to fix is one task, and asking for the fixes closes the drawer — the suggested changes come back on the page, never in the drawer (`findingsInDrawer` on `pc-recipe-review-request`, off on the recipe page). The suggested changes of "Get suggestions", and the suggestions left waiting from before, open the same way (`suggestionsInDrawer` on `pc-recipe-revision-request`): reading what would change and saying yes or no to each is one task, a decision closes the drawer, and the page keeps one line saying what was decided and the way back in. Nothing opens on top of a drawer except a confirmation.

**A dialog** (`PcDialogComponent`) hosts one short thing that does not need the page in view: creating something new from a few fields, or picking one thing from a list. It interrupts, so it is brief.

**A lightbox** (`PcLightboxComponent`) shows one picture larger than the page has room for, and nothing else: no form, no task, no second picture beside it. The picture is the consumer's own `<img>`, held to the window's height and to its own pixels, so it is never scaled past the size it was made at. What is known about the picture goes in its caption, and a consumer with a set of pictures puts Previous and Next in its footer and moves between them itself. The control that opens it is a button beside the picture reading "View larger", not the picture itself: a picture can hold a control of its own, and its alt text is not the name of an action. `QuickRecipeComponent` is the reference for one picture, `ContentPipelineImageLightboxComponent` for a set.

**A confirmation** is none of these. It is `ConfirmService`; see "Confirmations".

**The consent banner** is none of these either. It is `PcConsentBarComponent` (`pc-consent-bar`), held to the bottom of the window until this browser has answered, and drawn only in the browser — the server cannot know what a visitor said. It is not modal: it traps no focus and leaves the page usable, because a visitor may read before answering. While it shows, the document's `scroll-padding-bottom` is its height, so a control that takes focus scrolls clear of it (WCAG 2.2 2.4.11). "Accept all" and "Reject all" are the same button side by side, and "Choose" shows a `pc-switch` for each purpose, all off. `ConsentBannerComponent` (`src/app/core/consent/`) is the one consumer; the words are the server's.

When two fit, ask in order: does the cook need to see the page to do this? Then a drawer. Would they want its address? Then a page. Otherwise a dialog.

What a drawer does, so a feature does not have to:

- **It asks to close; it does not close.** Escape, the scrim and the close control each emit `closeRequested` with which one it was, and the drawer stays open until the consumer sets `open` to false. A drawer holding unsaved edits answers through `ConfirmService` and closes only on "Discard"; one holding nothing closes at once. A Cancel button in the footer goes through the same handler.
- **The page behind is inert, not merely covered.** While open, the drawer moves its scrim and panel to `<body>` and makes everything else there `inert`, so nothing underneath can be clicked, tabbed to or read out. That move is also what puts it above the site header: the scrim is on `--pc-z-overlay` and the panel on `--pc-z-modal`, and it adds no layer of its own. A spec finds an open drawer from `document.body`, not from its fixture.
- **A toast raised while a drawer is open is not announced,** because the toast region is part of what is inert. What a drawer's own task has to say — saved, refused — goes in a `pc-notice` inside the drawer.
- **Focus goes in, stays in, and comes back.** It lands on the panel, so the heading and description are read, or on an element in the body carrying `autofocus`. Tab wraps inside. If focus is lost to the page body while the drawer is open — a task inside removed or disabled the control that held it — Escape still asks to close and Tab comes back to the panel, unless a confirmation is raised over the drawer, whose keys are its own. On close it returns to the control that opened the drawer — including when the close came from "Discard" in a confirmation, which is holding focus at that moment. A page that wants focus somewhere else moves it after the drawer has closed.
- **Only the body scrolls.** The header and footer stay put, the page behind is locked, and the `<body>` styles it changed to do that are put back exactly as they were.
- **At `40rem` and narrower it is a full-screen sheet,** for both widths. That is the breakpoint `--pc-page-gutter` drops at, and where a 1280px window lands at 200% zoom. A media query cannot read a token, so the number is written in the component and here.
- **It slides on `--pc-duration-normal` and `--pc-ease`,** and does not move at all under `prefers-reduced-motion`.

`PcDialogComponent` and `PcLightboxComponent` share the focus return, the Tab trap and the scroll lock (`modal-surface.ts`, internal to the library). Each stays where it is in the DOM and does not make the page inert. They are two components: a drawer is not a dialog variant, and neither takes an input that turns it into the other.

### Warmth inside the app

The app takes the logo's accents and keeps them for where you are, not for decoration: no scroll reveal, no
colour-blocked bands, no decorative photography. It stays a tool that scans fast.

**An area has one tone.** Four areas wear an accent, and nothing else does:

| Area                       | Tone          |
| -------------------------- | ------------- |
| Pantry                     | basil         |
| Shopping list and grocery  | orange        |
| Meal plan                  | amber         |
| Cook mode                  | tomato        |
| Every other page           | none: teal    |

- **The route owns it.** A route declares `data: { tone }` — on a section's parent route, so every page below it
  inherits the tone — and the site frame (`SiteFrameComponent`) sets `data-pc-tone` on `<main>`, the deepest route that
  names one winning, as with `pageWidth`. A feature stylesheet or template neither sets `data-pc-tone` nor
  declares a `--pc-tone*`; the page contract's `tone` rule fails one that does.
- **A drawer keeps the tone of the page that opened it.** `pc-drawer` moves its panel to `<body>` while open,
  outside the frame, so the panel copies the nearest `data-pc-tone` above it as it goes. A dialog and a lightbox
  stay where they are and inherit it. The site header and footer sit outside `<main>` and never take a tone.
- **Parts draw with four tokens.** These are `--pc-tone` (a fill or an edge), `--pc-tone-soft` (a tint),
  `--pc-tone-text` (the tone as text) and `--pc-tone-on` (text or a glyph on a `--pc-tone` fill). With no tone set
  they are the primary's four, so on the page a part written against them looks as it did on an untoned page.
  Two pairs are the exception, neutral rather than the primary's when no tone is set, because teal there would
  put the action colour where no action is: the rule under a page head (`--pc-tone-rule`) and a media card's
  no-picture panel and its drawing (`--pc-tone-panel`, `--pc-tone-panel-ink`).
- **Sparingly.** The tone marks where you are: the head's icon tile and hairline (D3), a toned flow's progress and
  stepper, an illustration (D5) and the panel a card without a picture draws it on (AU.2.6). It is never the primary action — Save, Add to list and Start cook mode stay teal,
  the action colour on every page — and never the site header, body text, a field, or a section's background. The one
  exception to the last is the single featured card a page may have (AU.3.3), whose surface is
  `--pc-tone-soft` mixed four parts to one with the sheet.
- **At most one featured card per page.** `featured` on `pc-card` (or `pc-topic-card`) marks the one topic that
  matters most there — the dashboard's most urgent, say, or My Day's top three or "Up next" — with the tool's tint (the primary's on an untoned page)
  and an edge in the tool's colour. Two of them feature nothing, so a page never has a second, and a list never
  features its items. Hold its actions to primary, secondary and text buttons: a ghost button's edge is lost on the
  tint. Under forced colours the tint goes, so its edge doubles. The tint is mixed with the sheet because on a pure tint a link fell to 4.41:1 in CreatorPantry; mixed, ink,
  muted ink and a teal link all clear 4.5:1 on it in every tone and both themes, which `design-system.spec.ts`
  measures.
- **A tone is not a status.** The accents still colour badges and status pills, where a word and a glyph carry
  the state, so the Direction's "tools and states" stands. The tone is the accent picked for a tool's identity,
  and nothing reads as success, warning or "made by AI" because of it.
- **One area, one tone, everywhere it appears.** A link into the pantry is basil wherever it is drawn as the area.
- **Measured.** In both themes, `--pc-tone-text` clears 4.5:1 on `--pc-bg`, every surface, `--pc-field-bg` and its
  own soft tint, and `--pc-tone-on` clears 4.5:1 on `--pc-tone`. Each accent's text is a step darker than its fill
  in the light theme (amber's is `#835500`), and amber's ink is dark in both themes. `design-system.spec.ts`
  measures every pair; `palette.md` lists the worst case of each.

**A dark card is a teal-black sheet.** A `pc-card` in the dark theme is `--pc-surface` edged in `--pc-card-edge`
(`--pc-border-strong` there): a sheet raised off the page, sharing its fill and edge with `pc-dialog` and
`pc-lightbox`, not a light island on it. It re-declares no token, so everything inside reads the page's own colours
at the page's own ratios, and the edge draws the sheet because its fill barely stands off the page.
`design-system.spec.ts`, "inside a card", measures every pair inside an untoned frame and each toned one, in both
themes.

**The page head says which tool (D3)** (AU.2.5). A page projects its section's own nav icon into
`[pcPageHeadIcon]`, and the head draws it on a 3rem tile of `--pc-tone` in `--pc-tone-on`, beside the title. It is
a slot, not a name, because a section's icon is the app's and the library names no section; the tile is
`aria-hidden`, and the heading stays the name. The rule under the head is `--pc-tone-rule`: a 2px line in the tool's
colour on a toned page, and the neutral hairline on an untoned one — not teal, which would put the action
colour under a title where no action is. A detail page may project its record's own `<img>` into
`[pcPageHeadMedia]` — never a URL, so the feature authorises and loads its own bytes — framed at 4:3, beside the
title once the head is 34rem wide (a container query on the head, not the window) and above it below that. The
title keeps `--pc-font-size-title` and stays the one `h1`. The display size and the brush underline stay the public
hero's (Content hierarchy, above). The media slot holds the thing itself or nothing, never a stand-in or a
decoration: the picture, or one wrapper around it, and never a control. Its `alt` is the feature's to give — the
asset's stored alt text, describing what is visible, never a filename or the recipe's name dressed up as a
description; `alt=""` only where the title beside it already says everything the picture shows. The icon slot holds
a decorative, non-focusable icon, because the tile around it is hidden from assistive technology.

**Content arrives once, gently (D4)** (AU.3.4). The first time a route's content or a result renders, it fades
in and rises `--pc-enter-distance` over `--pc-duration-enter`. Several things arriving together land
`--pc-enter-stagger` apart, in the order they were built — a group of option cards, each its own arrival; not the
rows inside one list, which rise as the one block the shell marks. The library applies it where it is always
right — a list shell's ready content, a generated result arriving, a group of options — and pages do not apply
it themselves. It does not replay on a filter change, a save or a re-render.
There is no scroll reveal, and under `prefers-reduced-motion` nothing moves and nothing waits. `global.scss` zeroes
durations but not delays, so the entrance clears its stagger delay there too; otherwise a list item would sit
invisible for its turn.

`PcEnterDirective` (`[pcEnter]`) is how that is done. It marks an arriving element `data-pc-enter`, and
`global.scss` holds the `pc-enter` keyframes keyed on that attribute, because a directive carries no styles of
its own. The marking is the only thing that hides anything: nothing in the sheet touches an element the
directive has not marked, so a sheet that never loaded, a page without script and an entrance that has finished
all leave content that was never hidden — the same way round as `LandingRevealDirective`, and the reason neither
is written as CSS that hides and script that reveals. Everything created in one change-detection pass is one
arrival and lands in creation order, capped at five steps, so a group of cards staggers without a page counting
them. It animates once: a CSS animation declares the once, the input is read in `ngOnInit` and never again, and
the attribute comes off when the animation ends, so a later DOM move cannot restart it. Hiding an element mid-arrival
cancels its animation without ending it, so a cancelled animation clears the mark too, or a `[hidden]` tab panel
would arrive again when it was shown. Focus arriving ends it early: `global.scss`'s `:focus-within` stops the
animation in the same style recalculation, synchronously, and the directive's `focusin` then clears the mark on
the change detection that follows — two mechanisms because a signal written in a handler is a frame late, and
`pc-list-shell`'s ready region is focusable, so a cook tabbing into a list that has just landed must not find
the focus ring on something transparent. Print turns it off outright: paper renders the whole document at once and need not run an animation,
and the animation fills backwards. `[pcEnter]="false"` writes nothing at all, which is how the list shell arrives
on its first ready and not on a reload — once per shell, so a shell reused for another record's list does not
arrive again either. Of the three, only the list shell is on a page today: `pc-generated` and `pc-option-card`
are built and placed by AU.4.1 onwards, and the entrance switches on with them.

The page contract's `enter` rule guards the three entrance tokens, the `pc-enter` keyframes and
`data-pc-enter` — the parts a feature would reach for to rebuild this. It does not claim every fade-and-rise:
a tab panel's switch and the public hero's collage are motion about something else. Nor does it forbid
`[pcEnter]` in a feature template, so that a later document can hand pages the entrance without a check being
loosened to let them through.

**An empty state is drawn (D5)** (AU.2.4). `pc-illustration` holds a small set of line drawings — `recipe` (a
recipe card and a bowl), `picture` (a plated dish under steam), `pantry` (jars on a shelf), `basket` (a shopping
basket), `article` (a page and a pen), `calendar`, `pot` (a pot on the boil), `search` and `sparkle` —
drawn for this library as inline SVG in `currentColor`, on a faint wash of the same colour, so each takes the tone
it sits in and both themes. They are `aria-hidden`: the title and sentence beside one say everything it shows.
They are not stock, not traced, not generated by a model, and no drawing of food carries a claim. Give
`pc-empty-state` an `illustration` and a first-use state becomes the roomy layout — the drawing at 7rem in
`--pc-tone-text`, the title at `--pc-font-size-xl`, the sentence at `--pc-font-size-md`, then its one action — while
a no-results state stays compact with a small `search`. A part of a form with nothing in it yet — a recipe picker
over an empty library (AU.5.2) — is compact too, but draws what is missing (`recipe`) rather than a search: nothing
was searched for. So is a topic with nothing in it on a page of topics, drawn as what that topic is about (the
dashboard's quiet topics). My Day's lead card shows both sizes (AU.6.2). Under its own "Up next", an empty day is
the roomy `calendar` with "Open My Week". A day whose work is all done or all waiting is the compact `calendar`,
because the Done or Waiting card follows it. The card keeps its heading id, so focus that was in it has somewhere
to land, and it is not featured: nothing to do next is not what matters most. Without one it keeps the older glyph in a disc, so a page
changes only when its own prompt draws it. The page contract fails a feature stylesheet that draws its own.

**Loading holds the space of what is coming** (AU.2.3, AU.7). `pc-skeleton` lays out the shape about to arrive —
`line` (a block of them varies in width and ends short, as text does), `block`, `circle`, or `card`, a
`pc-media-card` silhouette that lays a `count` of itself out as a card grid, its picture 4:3 unless `pictureAspect`
names the shape of the pictures coming (a run of generated ones, AU.5.2) — and draws it, in `--pc-skeleton-base`
with a band of `--pc-skeleton-shine` sweeping across it over `--pc-duration-sweep`, so what replaces it lands where
it was and nothing around it jumps. **The shapes are the sign that something is coming; a skeleton draws no
spinner.** A region built of several skeletons — a draft's title, panel and lines, the dashboard's placeholder
cards — reads as one thing arriving, not as several spinners turning at once. `pc-spinner` is kept for something
happening now: a busy button, and a `pc-status-pill` marked `busy` for a process that is running — an AI request
queued or being worked on, whose pill turns in place of its glyph while the page's checks reach the server and stops
when they do not, since a stale state is not known to be running. A `progress` pill is not busy by itself: "Drafting"
on a card is a state, not something turning over. Under reduced motion the shine stands still and the shapes are the
plain base colour; in forced colours they are outlined in `GrayText`. Its host is `aria-hidden`; the region that is
loading carries `aria-busy` and one visually hidden status sentence, so a screen reader hears that it is
loading exactly once. `pc-list-shell` does all of this itself: while loading it draws `loadingLayout` (`rows`, the
default, or `cards` — which a library of media cards passes, or its skeleton will not match the grid that replaces
it). A list that is neither — a board's named columns — projects its own `[pcListShellLoading]`, which the shell draws
in place of its skeleton, hidden from a screen reader, under the same status and `aria-busy` (AU.6.1). Its status region is always in the page, outside the busy body, and only its words change, because a live
region that is inserted with its text, or held inside a busy subtree, may not be read. While the list is empty
its pagination footer is offscreen, so a result summary there is still announced but no longer repeats the empty
state above it; it is not hidden while loading, so a pager fetching the next page keeps the cook's focus.
`pc-toolbar`'s `loading` marks the toolbar busy and says nothing, because the list under it is what announces. The target is that no
page shows a visible "Loading…" sentence, except a pager button saying "Loading more…" while it fetches; about
thirty feature sentences and two "Loading…" button labels still do, and AU.7 removes them. The page head's
title is never a loading sentence: it is the route's title, or a skeleton line where the record's title will be.

**A button that is waiting** is not loading: nothing is on its way to a region, the cook pressed something and
is waiting for it. `pcButton`'s `busy` says so — it sets `aria-busy` while true and nothing while false, and draws
`pc-spinner` before the label: one arc of a ring, `1em`, in the label's own colour, turning once every
`--pc-duration-spinner` and still under reduced motion. It is `aria-hidden`, since `aria-busy` and the words already
say it, and the button stays at full strength while busy rather than fading like one that will not act. The
button's words say what it is doing ("Saving…", "Asking…"), which are the feature's. Whether it is `disabled` or
stays focusable with `aria-disabled` while it waits is the feature's too, and `busy` touches neither: a button that
was focused when it was pressed stays `aria-disabled` so focus is not dropped. A feature draws no spinner of its
own. What says the button is busy is
the feature's own state — a `signal(false)` set around the request, or a status in its state union — bound to both
`[busy]` and the words, so a button whose label changes to "Saving…" always draws the spinner too. Clear that flag
as soon as the request answers, before any early return for an answer that is no longer wanted, so a button is
never left busy over nothing. There is no minimum: on a real network the spinner shows for as long as the request
takes. A generation that outlives its request is not this: it is `AiOperationTracker`'s.

**A wait with no shape yet** is the one place for a bar. Between a click on a link and the page that answers it,
there is no region to hold a skeleton in — every route loads its code lazily, and on a real network the first visit
to one takes a moment. `pc-loading-bar` runs along the site header's bottom edge for that, laid over its hairline so nothing below moves: a short
`--pc-primary` segment sweeping at `--pc-duration-sweep`'s "still coming" pace, untoned because the header is chrome. It
shows only once a navigation has lasted 200ms, fades as soon as it ends, and says "Opening the page" once through
an always-present hidden status. The site header drives it from the router's `currentNavigation`, never from HTTP: a
page's own reads draw their skeletons, and polling or a background refresh never lights it. A page does not use
it; under reduced motion it is a still bar.

### What the build checks

Before anything else about a new page, say which of the three shapes it is — a library, a detail page or a flow. A page that is none of them is a question to raise, not a fourth shape to draw.

`scripts/check-page-contract.mjs` runs first in `npm test` and fails the run when a page drifts from this section. Karma runs in a browser and cannot read a stylesheet from disk, which is why it is a script and not a spec; `scripts/check-page-contract.test.mjs` runs before it and proves each rule still fires. Two rules judge routed pages only, and the rest judge every template and stylesheet under `src/app` but the showcase, because a part redrawn in a child component is still redrawn. The public pages under `src/app/public/` are judged by every part rule and by the three `public-*` rules in place of `frame`, `one-h1` and `page-head`.

| Rule | Fails when | Use instead |
| --- | --- | --- |
| `frame` | a routed page's `:host` sets `padding`, `margin`, `width`, `max-width` or their logical forms | the site frame, and `data: { pageWidth }` on the route |
| `one-h1` | any template renders an `<h1>` | `pc-page-head`, which prints the one `h1` |
| `page-head` | a routed page has no `pc-page-head` or renders a `<header>`; a stylesheet styles `.page-head`, `.page-header`, `.page-title`, `.back`, `.breadcrumb`, or an icon tile or head picture of its own (`.page-icon`, `.head-icon`, `.title-icon`, `.head-media`, `.page-media`, `.title-media`) | `pc-page-head` and `a[pcBackLink]` |
| `card-grid` | a stylesheet styles `.grid`, `.card-grid` or `.cards`, or lays out a `repeat(auto-fill, …)` or `repeat(auto-fit, …)` grid | `ul[pcCardGrid]`; `pc-field-row` for short fields; `dl[pcFacts]` for terms and values |
| `facts` | a stylesheet styles `.facts` or `.fact` | `dl[pcFacts]` of `div[pcFact]` |
| `toolbar-field` | a stylesheet styles `.search-field`, `.select-field` or `input[type=search]`; a search input sits outside both `pc-search-field` and `pc-field` | `pc-search-field` and `pc-select-field` in a toolbar; `pc-field` where the search has a visible label |
| `board` | a stylesheet styles `.board`, `.board-column`, `.lane`, `.lanes` or `.kanban` | `pc-board-column` inside `[pcBoard]` |
| `stepper` | a stylesheet styles `.step-list`, `.steps` or `.stepper` | `pc-stepper` |
| `chip` | a stylesheet styles `.chip` or `.chips` | `button[pcChip]` in a `[pcChipGroup]` |
| `ruled-list` | a stylesheet styles `.ruled`, `.ruled-list`, `.ruled-rows`, `.notepad`, `.ingredient-lines` or `.method-steps` | `ul[pcRuledList]` / `ol[pcRuledList]`, on a `pc-sheet` |
| `option-card` | a stylesheet styles `.option-card`, `.option-cards`, `.variant-card` or the concept studio's old `.concept-card`, `.concept-title` or `.concept-dietary` | `pc-option-card` in a `ul[pcCardGrid]`; `pc-choice-group` for a form's answer |
| `stat-tile` | a stylesheet styles `.stat`, `.stats`, `.stat-tile`, `.stat-tiles`, `.kpi`, `.kpis`, `.figure-tile` or `.figure-tiles` | `pc-stat-tile` in a `ul[pcCardGrid]` |
| `drawer` | a feature stylesheet sets `position: fixed` or slides with `translateX` | `pc-drawer`, `pc-dialog`, or `pc-lightbox` for a picture |
| `illustration` | a stylesheet styles `.illustration`, `.illustrations`, `.empty-art`, `.empty-illustration`, `.spot-art`, `.no-picture`, `.picture-panel` or `.picture-placeholder`, or reads `--pc-tone-panel`; a template under `features/` draws an inline `<svg>` | `pc-illustration`, `pc-empty-state`'s `illustration`, `pc-media-card`'s panel, or `pc-icon` for a control's picture |
| `generated` | a template has an element whose whole text, in any case, is a label for generated output — "Drafted by AI", "Made by AI", "Read by AI", "Written by AI", "Written for you", "AI generated", "AI suggested", "AI draft", "Generated" or "Generated draft". A label held in TypeScript (a status or source vocabulary) is not seen | `pc-generated-label`, or `pc-generated` around the output |
| `skeleton` | a stylesheet styles a class beginning `skeleton` or `shimmer`, draws with a `--pc-skeleton-*` token or the old sweep, or a keyframe animates `background-position` | `pc-skeleton`, or `pc-list-shell`'s `loadingLayout` |
| `spinner` | a stylesheet styles a class containing `spinner`, beginning `loader`, or named `.spin`, or a keyframe turns something (`rotate`) | `pc-spinner`; a busy `pcButton` and a busy `pc-status-pill` already draw it, and a loading region draws `pc-skeleton`, not a spinner |
| `loading` | a template shows, outside a `.pc-sr-only` element, text or a string beginning "Loading", "Reading", "Checking", "Finding", "Looking", "Counting", "Opening", "Fetching", "Comparing", "Picking up" or "Taking you" and ending "…"; a button's own label may say anything but a bare "Loading…", and "Loading more…" belongs on the pager button. Text bound from code is not seen, and a sentence about the cook's own action ("Saving…", "Asking…") is not one | the shape that is coming in `pc-skeleton` inside `aria-busy`, and one always-present `p.pc-sr-only[role=status]` whose words are there only while it loads (AU.7) |
| `button-busy` | a template writes `aria-busy`, bound or static, on a `pcButton`, or a `pcButton`'s words turn to "…" while it waits (`{{ saving() ? 'Saving…' : 'Save' }}`) with no `[busy]` | `[busy]` on the button; its words and its `disabled` or `aria-disabled` stay the feature's |
| `tone` | a template sets `data-pc-tone`, or a stylesheet selects on `[data-pc-tone]` or declares a `--pc-tone*` (the site frame is the one exemption) | `data: { tone }` on the route; read `--pc-tone`, `-soft`, `-text`, `-on` |
| `utilities` | a stylesheet styles `.pc-muted`, `.pc-actions` or `.pc-disclosure`, or keeps a private `.muted` or `.actions` | the class from `global.scss`, with a second class of the feature's own for anything more it needs — a measure, a larger size |
| `public-h1` | a public page's headline template (the landing hero, the legal page) renders other than one `<h1>`, or any other public template renders one | the hero's `h1`, or the legal document's title; sections start at `h2` |
| `public-frame` | a public rule that caps a width and pads its sides uses anything but a public width (or `--pc-measure-prose`) and `--pc-public-gutter`; a public `:host` sets `padding`, `margin` or `width`; outside the hero, a `max-width` or `max-inline-size` is a literal length. The size of a part — a column, a toggle, a marker — is not a measure and is not judged | the `--pc-public-*` tokens ("The public page") |
| `public-control` | a public template renders a `<button>` without `pcButton` | `<button pcButton>` or `<a pcButton>` |
| `public-image` | a public template renders an `<img>` that does not bind `alt`, `width` and `height` | each bound, plainly or as `[attr.…]`; an empty `alt` where the uploader wrote none |

The class-name rules are by name on purpose: the names are the ones 94 stylesheets used for these parts, and a private rule under one of them is how each was redrawn. A thing that merely shares a name — a line of file details called `.facts` — is renamed for what it is.

A rule is never loosened to let a file through. The file is fixed, or it is listed in `EXEMPTIONS` at the top of the script with the rule it is excused from and the reason, so granting one costs a line a reviewer reads; an exemption that no longer excuses anything fails the run too. The one standing today is the site frame's `tone`: the frame is where a route's `data: { tone }` becomes `data-pc-tone`, which is what the rule sends every feature to.

## Kitchen parts

The parts the recipe page (`index.html`) and search (`search.html`) mockups are built from. Each is in the library
because it is domain-neutral enough to draw — it renders the server's figures and states — while what it means
(scaling, matching, merging, saving) stays in the feature and on the server (`.claude/rules/frontend.md`, "Data and
errors"). The page contract's `kitchen-part` and `badge` rules fail a feature that redraws one.

| Part | What it is | Its states |
| --- | --- | --- |
| `pc-pantry-status` | One ingredient line's match, a glyph and a word on `--pc-status-*` | `have`, `low`, `missing`, `always`; a particular `label` ("In fridge") keeps the state's glyph |
| `pc-pantry-match` | The recipe page's banner: "You have 9 of 12 ingredients", a named bar, the missing and low lines by name, one projected action | with or without missing and low lines; hydrated in the browser only |
| `pc-match-bar` | A search card's "You have 9 of 12 · 3 to buy" over a bar | `good` (≥ 75%) draws basil; below it neutral |
| `pc-servings-stepper` | Labelled − count +, a polite `<output>` | at `min` and `max` the button is `aria-disabled` and keeps focus; `disabled` |
| `pc-segmented` | Two to four pressed buttons (US / Metric), arrow keys move and choose | one pressed |
| `pc-switch` | `role="switch"` named by its visible label, with an optional description | on (thumb across, tick, filled track), off, disabled |
| `pc-timer-button` | A step's timer on tomato; emits `start`, `pause`, `resume` or `reset` by state; `duration` names a length that is not whole minutes | `idle`, `running`, `paused`, `done` (announced once, assertively) |
| `pc-rating` | Stars: a read-out (`role="img"`, "4.8 out of 5") or a radio group | display; input with one radio per star |
| `pc-token-chip` | An active filter with a 44px remove button ("Remove filter: chicken") | `include` (+, teal), `exclude` (−, tomato), `active` |
| `pc-check-row` | A drawn checkbox line: quantity, words, a trailing status outside the label, on a line of its own when there is no room beside the words — at the row's end there too with `trailing`, for a status that is controls; in a ruled list its box takes the row's dot | unchecked, checked (struck through, dimmed, still announced), disabled; on paper its words alone |
| `pc-aisle-group` | A list's aisle: an uppercase name over its rows, a named group | — |
| `pc-plan-day` | One day of a plan: day, projected meal, note | `today` (`aria-current="date"`, toned edge), `empty` (dashed) |
| `pc-count-badge` | The header's count on `--pc-orange`, read with its button's name | hidden at 0, `99+` above `max` |
| `pc-avatar` | Initials on the primary's tint, or the consumer's projected picture | `sm`, `md`, `lg`; named, or `decorative` beside the name |
| `pc-recipe-card` | A `pc-media-card` with a recipe's facts: picture, Tested badge, title link, rating, time, level, an optional match bar, a save toggle and actions | tested or not; saved, not saved, or unknown (no toggle) |

The mockups' other parts are the ported library's: a tag is `pc-badge` (the test kitchen's "Tested" is
`<pc-badge tone="basil"><pc-icon name="check" />Tested</pc-badge>`), a pill is `button[pcChip]`, the search field is
`pc-search-field`, a progress bar is `pc-progress`, an option card `pc-option-card`, a notice `pc-notice` and a
skeleton `pc-skeleton`. The showcase (`/design-system`) draws every one, in both themes.

## Fonts and the document CSP

**Fredoka and DM Sans are self-hosted.** They come from `@fontsource-variable/fredoka` and
`@fontsource-variable/dm-sans`, listed in `angular.json`'s `styles` ahead of `src/styles.scss`, and the build copies
their `woff2` files into its own `media/`. No request leaves PantryCooks for a font, so a visitor's address never
reaches a font host (NF-09), the recipe page makes no extra connection (NF-02), and the document CSP names no font
host. Each face is `font-display: swap`; the token stacks fall back to the system sans until it lands.

**Every inline style and script carries the response's nonce.** Angular writes component styles as `<style>`
elements, and a server-rendered page carries the event-replay script inline. The gateway makes a nonce per response,
forwards it to the host that renders the document (`X-PantryCooks-Csp-Nonce`), and names it in the policy
(`DocumentNonce` and `EdgeHardening.DocumentContentSecurityPolicyFor` in ServiceDefaults). The SSR host hands it to
Angular (`provideServerCspNonce`, `src/app/core/csp-nonce.ts`); the web host writes it onto the signed-in shell's
`<pc-root ngCspNonce>`, where Angular reads it for every style it adds later. Style **attributes** are allowed inline
(`style-src-attr 'unsafe-inline'`): a nonce cannot name an attribute, and a server-rendered page holds the ones
Angular's style bindings wrote, which hydration does not write again. So:

- a feature never writes an inline `<style>` or `<script>` of its own, and never an `on…=` handler;
- critical-CSS inlining is off in both builds (`optimization.styles.inlineCritical: false`), because it writes an
  inline `onload` handler;
- a page that carries a nonce is never shared between visitors at an edge cache.

## Confirmations

A confirmation — a question with two answers, one of which loses work the cook cannot recover — is a SweetAlert2 modal raised by `ConfirmService` (`src/app/core/confirm.service.ts`), never hand-built markup and never `PcDialogComponent`. `PcDialogComponent` stays the right surface for a modal that _hosts_ something, such as the workspace-creation form.

The popup is appended to `<body>`, outside Angular's style encapsulation, so it is themed in `src/styles.scss` through the `pc-swal*` class names with `buttonsStyling: false`. Every value there is a `--pc-*` token, which is what makes a confirmation follow `data-pc-theme` into dark mode rather than arriving in SweetAlert2's own palette. Confirm wording names the action ("Discard changes"), never "OK"; the cancelling button holds focus; and dismissing by Escape, backdrop or close always means "stay".

A browser close, refresh or full navigation cannot be confirmed this way — the browser shows its own message — so that path remains a `beforeunload` listener.

## Accessibility baseline

Target WCAG 2.2 AA. Preserve visible focus. Do not communicate status by color alone. Touch targets should be at least 40px. Dialogs, drawers and lightboxes require a title and close action, hold Tab inside themselves, and return focus to what opened them. Form errors remain adjacent to their field and use `role="alert"`. `global.scss` honors `prefers-reduced-motion: reduce` for every animation/transition; do not add motion that bypasses it.

### The focus ring

**The ring is opaque, and it is the one thing on screen that says where the keyboard is.** `--pc-focus` is
`var(--pc-primary)` at full strength — Pantry teal — drawn by one rule, `:focus-visible { outline: 3px solid
var(--pc-focus); outline-offset: 2px }` in `global.scss`. A translucent ring takes the lightness of whatever is under
it and fails WCAG 2.2 1.4.11's 3:1, which is why it is solid. Teal is 6.77:1 on the light page and 8.54:1 on the dark
one (`palette.md`), and `design-system.spec.ts` holds it at 3:1 on every surface and every soft tint, in both themes,
on the page and inside a card.

**The colour is always the token.** A component may set its own width or offset — several do, where the global 3px at
+2px would be clipped or collide with a neighbour — but none names a colour of its own. A focus rule with a literal
colour in it, or a colour mixed into `transparent`, is a defect.

Three things follow, and they are decisions rather than oversights:

- **The 2px gap is what separates the ring from the control it rings, not the ring's colour.** A focused primary
  button is teal fill, 2px of page, teal ring; the page showing between them is what makes the indicator findable.
- **Nothing re-declares the ring, a card included.** A card is a sheet that re-declares no token, so the page's ring
  reads on it at the page's ratios.
- **Primary as text on a soft fill is `--pc-primary-text`**, never the raw `--pc-primary`: a badge, a status pill, a
  pressed chip, a notice's glyph and a picked choice tile's edge all say so. The two are one colour today; the rule
  stands because `--pc-primary-text` is the token a surface that re-declared its palette would change.
- **A refused field keeps the ordinary ring**, rather than turning it red. `pc-field` draws its ring as a `box-shadow`
  inside a transparent outline, so it is the one indicator the token alone does not reach, and the spec measures it
  separately. The error is said three other ways: the `--pc-danger` border, the `!` glyph and the message in
  `role="alert"`.

Nothing in the library draws a focus ring over a photograph: `pc-lightbox` puts its close control on a `--pc-surface`
panel rather than on the scrim, and `pc-media-card` and `pc-recipe-card` ring the title outside the picture. A new
component that wants a ring on an image is a question to raise, because no single colour answers it. Every control
drawn on a tint (`pc-chip` when pressed, `pc-quick-action`, `pc-token-chip`) rings itself at a positive offset, so the
ring lands on the surface the control sits on rather than on its own fill.

## Meters and figures

A meter reads as an amount when the question is "how much have I got" and as a percentage when it is "how far through is this". `PcProgressComponent` does both: `valueText` replaces the percentage figure and is announced as `aria-valuetext`, so a screen reader hears the same words a sighted reader sees rather than a fraction nobody asked for.

Its `tone` colours the fill and does nothing else — it adds no glyph, changes no text and changes no ARIA. That is deliberate: a bar that only changed colour would be status by colour alone. Pair a toned meter with a `PcStatusPillComponent` naming the state in a word, and the meter's colour becomes the quieter half of something already said.

A figure is bold `--pc-font-sans`, not the display face: metrics are read, not declaimed. Put the reading measure on a wrapper free to shrink rather than on the track, where a `max-width` becomes the meter's floor instead of its ceiling.

**A figure on its own is `PcStatTileComponent`** (AU.3.3, APP-008): the number at `--pc-font-size-2xl` with what it
counts in words beside it, as one sentence ("12 recipes waiting for review"), never a bare number. Under it an
optional sentence of `context`, and an optional link (`[pcStatTileLink]`, the feature's own `<a>`, named by what it
opens) at the foot, so a row of tiles lines its links up. The figure is the server's count as the feature formats
it: the tile adds no precision, no unit and no arithmetic, and a page derives none (the dashboard rule). There is
no trend arrow and no delta; a comparison appears only when the server sends one, and then as words in `context`.
A figure that could not be read keeps its tile and label, leaves `value` empty and says so in a `pc-notice` in the
default slot. A page whose figures all come from one answer that could not be read draws no tiles at all, and says
so once where the figures would be — the AI allowance page's error card — and a figure the product describes rather
than counts (an allowance in a unit other than credits) has no tile, because there is no number to show (AU.6.4). Tiles sit in `ul[pcCardGrid]`; the number is ink on a toned page too, never the tone. It is sized by
the tile, not the window: `--pc-font-size-2xl` is its ceiling, and a narrow tile sets it smaller, so a four-digit
count never runs out of its column. A feature draws no tile of its own: the page contract's `stat-tile` rule fails
a `.stat`, `.kpi` or `.figure-tile` in a feature stylesheet.

Toolbar arrow-key navigation (`PcToolbarComponent`) yields the arrow, `Home` and `End` keys to a focused text input, `<select>`, `<textarea>` or contenteditable, so a control in its search slot keeps its own caret and value behavior.

Its "More actions" disclosure appears only when the consumer projects something into `[pcToolbarOverflow]`. A control that opens onto an empty popover is a dead end for every user and a mislabeled target for a screen reader, so an empty slot hides the disclosure entirely — which also drops it out of the roving-tabindex sweep.

`PcTabsComponent`'s tablist wraps onto more rows rather than scrolling sideways. SC 1.4.10 (Reflow) asks for no horizontal scrolling at 320 CSS px, and a row of tabs is not two-dimensional content that earns the exception, so a long list that cannot fit gets a second row where a scroller would have hidden tabs off the edge. Each tab also carries `min-height: 2.5rem`, because the label's own line box left the target around 32px — short of the 40px above.

A consumer that selects a tab from elsewhere on the page — an in-page link that names a panel, say — calls
`selectTab(id)` and then `focusTab(id)`, because the selection is silent: without focus following it, a reader is
left where they clicked with nothing said about the panel that changed.

A `pc-tabs` may be nested inside another's `pc-tab-panel`; the recipe editor's Edit area does exactly that, with the form's three tabs inside it. Give each tablist its own `ariaLabel`, and keep tab ids unique across the two levels for the sake of the `panel-<id>`/`tab-<id>` element ids the panels are wired up with. Keyboard focus is safe either way: the outer tablist is a sibling of the projected panels rather than an ancestor, so an inner keypress never reaches the outer handler, and each instance's focus lookup is scoped to its own tablist rather than to its whole host subtree.

`PcFieldComponent` sets `box-sizing: border-box` on the control projected into it. The control is `width: 100%` and carries its own padding and a 1px border, so under the default `content-box` every field rendered about 28px wider than the column holding it. That stayed invisible for as long as forms sat in a roomy fixed-width column and surfaced as a horizontal scrollbar the moment one did not.

### The shape of a form

Every form in the app is built the same way, and `RecipeEditorComponent` is the reference because it is where
the shape was worked out. (Its Save is in the page head rather than under the form, because the form runs
across tabs and the head is the one place every tab can reach.) A form is a **card**, a **legend**, and **named sections** stacked `--pc-space-8`
apart. Nothing about that lives in a feature's stylesheet any more: a section is a
**`PcFormSectionComponent`**, and a line of short fields inside one is a **`PcFieldRowComponent`**.

A section carries four things and a consumer supplies them as inputs, never as markup: a `heading`, an
optional `intro` of one sentence, an optional `problem` — the server's word on the whole part when it refused
— and the fields projected into it. The section names itself from its own heading, and while a problem is
showing it is described by it, so a form that moves focus to a refused section reads the heading and then the
reason. `sectionId` gives the `<section>` an id for a form that scrolls or focuses it; it is already
`tabindex="-1"`, and never in the tab order.

**A field is a white sheet with an edge you can find.** `PcFieldComponent` draws every projected control on `--pc-field-bg` with a `--pc-border-control` edge, a ring of the action colour on focus (`--pc-ring-width`, solid rather than tinted — see "The focus ring" — inside a transparent outline so forced-colours mode keeps the system focus line), a drawn caret on a single `select`, a drawn pair of up and down arrows on a `type="number"` (the browser's own spin buttons are kept, invisible, over the same corner, so a click, a held press and the wheel still step the value; Firefox, which has none to restyle, keeps its own), and an error that carries a `!` glyph as well as its colour. Consecutive form sections are ruled off from one another by a hairline, the way a magazine rules between two parts of one piece; the form is still one thing under one Save.

**Fields stack, one per line, each capped at `--pc-measure-field`.** That is the default and it is most of
what a form is: a single column of controls at a readable width, with the rest of the card left empty beside
them. Empty space to the right of a field is the layout working, not a gap to fill — a control stretched to a
card's full width is harder to scan and no easier to fill in.

**A long form carries a section nav, and a wide one swaps it for two columns.** The rule above is about fields,
and it stands: they stack one per line at the measure. What makes a form a dozen fields long hard to use is its
length, so in a single column it carries a `pc-anchor-nav` over its sections, a wrapping row of links above them.
`RecipeEditorComponent`'s General tab is the reference. The nav scrolls to a section and focuses it, follows the
reader down the page. Every section stays rendered, so jumping mounts nothing and
loses no edit.

On a card wide enough that one column would leave a column's width empty down the whole page, the _sections_ sit
side by side instead, fields still stacked inside each: the long section takes one column for its full height and
the rest stack in the other. There the nav is hidden, because the whole form is on screen and a nav that only
repeats what is visible is clutter. The DOM order is unchanged, so the tab and reading order are the order they
are written in, and below the editor's own width threshold (a container query, so it answers a narrowed window and
200% zoom alike) it is one column with its nav again. Do this for a form that needs it, not by default: a short
form is better as a single column.

Type in a form is deliberate: a field's label is `--pc-font-size-sm` bold, its hint and error `--pc-font-size-sm`
regular, and a section's intro `--pc-font-size-md`. A hint at the extra-small size read as fine print next to the
label it explains; that is not a size to go back to.

A `pc-field-row` is the exception, not the tool for tidying a long form. It is for values that are short _and_
read as one set: three durations, a quantity and its unit. Prose, lists and anything with a `textarea` stay
stacked, however many of them there are — `Description` and `Headnote` sit one above the other in the recipe
editor for that reason, and four comma-separated list fields belong in a column too. Widen `minColumn` when a
row's fields need more room than the 14rem floor. A row of _quantities_ — minutes, a serving count, an amount —
sets `columns` too, because a row that shares the card out reaches past the right edge every field above it keeps
to, and puts a two-digit number in a box a third of the card wide. `[columns]="4"` holds the row to the measure and
divides it into four equal columns, so a quantity is a quarter of the line wherever it appears and lines up
with the one above it: the recipe editor's Timing, Serves and measured-batch rows are the reference. A lone
quantity goes in a row of its own for the same reason, and a field that needs two columns (a unit picker with its
Clear button) takes the `pc-span-2` class, and a short line of text that reads with a quantity beside it — the
yield's own wording and the serving count — shares a row as `pc-span-3` plus one column; `pc-stack-narrow` gives
a child the whole row below 30rem, where three columns no longer exist. Put the unit in the section's intro rather than every label, so the
labels fit a column.

A field projected straight into a section is capped at the measure; a field inside a _component_ projected
there is that component's business and is left alone, which is why the measure rule stops at a direct child.

Optionality is stated once, in a legend above the sections, never field by field: marking one optional field
among a dozen unmarked ones makes the rest read as required. Which way round the legend runs depends on the
form — the recipe editor marks its three required fields. A form where nothing is required and nothing is marked
needs no legend at all: the AI brief has none, because "every field is optional" only restated what the empty,
unmarked fields already show.

A form inside a multi-step flow puts that legend in the _shell_ rather than in each step, with its text on the
step's own definition: one implementation, and no step can forget it. `BrandSetupShellComponent` does this —
the legend is printed inside the step's topic card, above the step's sections — and it is why none of its
steps marks a field optional. `ContentPipelineShellComponent` does the same.

### What the product says about the thing on screen

Saved, refused, shelved, still working: one sentence, in a `PcNoticeComponent`. The recipe editor worked the
shape out as a `.banner` family and every screen written after it either copied those rules or drifted from
them — by the time this became a component there were four private versions of it.

Tone never carries the meaning on its own. Each of `neutral | success | warning | error` brings a glyph as well
as a fill, because someone who cannot tell two hues apart still has to be able to tell "saved" from "could not
save"; a consumer may replace the glyph but not switch it off. Liveness is the consumer's: it sets
`role="status"` or `role="alert"`, since only the consumer knows whether the sentence interrupts. A live region
also has to be in the DOM _before_ it has text to be announced reliably, which is what `quiet` is for — it
holds the place without a fill, padding or glyph. Content is projected, so an inline `Reload latest` sits in the
flow of the sentence it belongs to rather than under it.

Three utilities in `global.scss` carry the rest of what features kept re-declaring: `.pc-muted` for supporting
copy, `.pc-actions` for a wrapping row of buttons under the thing they act on (it takes no room while it has
no buttons in it), and `.pc-disclosure` for a `<details>` whose summary would otherwise sit under the 40px
target. A feature stylesheet neither restyles one nor keeps a private `.muted` or `.actions` beside it; the
build fails on either.

### Generated content

What a model made says so in words, wherever it is on screen and until the cook accepts it or replaces it
with their own (AU.3.1). `PcGeneratedLabelComponent` is the mark: a ✦, hidden from a screen reader, and the
words, which come from `kind` and are never passed in — "Drafted by AI" for words, "Made by AI" for a picture,
"Read by AI" for a reading of something the cook supplied. Before it the product said this four ways
("Written for you", "Written by AI", "AI generated", "Generated", "AI suggested"); one fact gets one sentence.
The two vocabularies held in TypeScript that said "Written for you" moved with their pages (AU.6.3). Brand setup
marks a drafted part with the label, not a pill. A saved prompt carries the label on its card and in its head,
and its source's own words, "Written for you" among them, are left only in "Where it came from", which is a fact
about the record, not the mark.

- **The label alone** goes where generated output already has an edge of its own: a post's card head, a
  long-form section's marks, under the alt-text field. A box around a card would be a box in a box.
- **`PcGeneratedComponent`** is the surface, for output that has none: the label first, the output, then the
  cook's decisions in `[pcGeneratedActions]` — accept, edit, discard — always last and taking no room when
  there are none. It is a group named by its label, so a screen reader hears "Drafted by AI" before the content.
- **A set of edged items takes the surface once, round the set** (AU.5.2): a grid of concepts or of pictures, each
  a card or a tile. The set has no edge of its own, and what the cook does with the set as a whole — try
  another brief, tidy away the rest — belongs in its `[pcGeneratedActions]`. One mark for the set, never one per
  item; a single edged item keeps the label alone.
- **Neutral, never a tone.** The label's edge and the surface's are a dashed `--pc-border-control`: the edge a
  cook already reads as "you can change this", dashed because a draft is not finished. Purple would put a
  second tone on four toned tools and make a tone mean "made by AI", which "Warmth inside the app" rules out.
  A record whose _kind_ is AI-made — a DAM asset, a prompt's source — keeps its `pc-badge`: that is what the
  thing is, not a draft awaiting a decision.
- **Provenance is the feature's text.** What made it and when, composed from what the server returned
  ("Venice, flux-dev", "gpt-4o · 25 Oct, 08:30"), and left out rather than guessed when it returned none. Never a
  prompt body, which is the cook's material, and never a token count or cost, which live on the allowance
  screen.
- **The words claim origin, not quality.** "Drafted by AI" says who wrote it, not that it is right, safe or
  checked. Any caution is a sentence of the feature's beside the label — "look that it shows the dish as
  written", "check it and change anything that is wrong" — and a reading always comes with one telling the
  cook to check it against the original, because "read" can sound like "verified". The words live in
  `CP_GENERATED_LABELS` and nowhere else, so a change to them is made there once.
- **Presentation only.** Neither part saves, accepts or discards anything, or decides when it shows. The feature
  takes the label away the moment the cook's own words replace the model's.

### Affiliate links

A link the site is paid for is `pc-affiliate-links`, in the application's `src/app/shared/affiliate-links/` rather than in
the library, because it is about how this site is paid (GR-09, RP.4.6). It draws the disclosure and the links as one card:
"We may earn a commission…" above them and "Affiliate link, <shop>" under each name, with the same words inside the link
for a screen reader. Give it a `heading` on a page made of titled cards, and none inside prose, where it is an aside.

It says nothing in colour, carries no price and no picture of a shop's, and stays off paper. The page contract's
`affiliate-link` rule fails a template that writes `rel="sponsored"` or an "Affiliate link" label of its own.

### Display ads

`pc-ad-slot`, in `src/app/shared/ad-slot/`, is a labelled space and the frame that fills it (MN-01, RP.4.7). It sits straight
in the page between cards, never in one, so an ad is never dressed as ours: a small muted "Advertisement" over a square-edged
box, centred. The box is 300×250, or 728×90 where its column is 728px wide, and has that size before there is an ad, after it
comes and if it never does. It is drawn on `--pc-surface-subtle` until then, with no skeleton: a shimmer would promise a
reader something they are waiting for.

The page contract's `ad-slot` rule fails an `<iframe>` anywhere else, an ad on another page, a third on one, and one inside a
card, a sheet, a list or the rail.

### Fitting a form into the width it has

Two CSS traps cost real time here, both worth recognising rather than rediscovering.

A grid track declared `auto` — which is what every `display: grid` gets when no `grid-template-columns` is given — has a floor of its content's **max-content** width. So one wide descendant, or one child with a `max-width`, can hold an entire single-column grid wider than the container and push the page sideways. Single-column layout grids that must be able to shrink take `grid-template-columns: minmax(0, 1fr)`. For the same reason a reading measure belongs on a wrapper that is free to shrink, not on the control itself, where the `max-width` simply becomes the track's floor.

`minmax()`'s first argument is also a hard floor, so `repeat(auto-fit, minmax(26rem, 1fr))` keeps a single 26rem track in a container narrower than 26rem instead of shrinking. Where the pattern is genuinely "as many as fit", clamp the floor: `minmax(min(26rem, 100%), 1fr)`. Where the content is a fixed pair, say so with `repeat(2, minmax(0, 1fr))` under a container query — `auto-fit` on a fixed pair lays down a third track on a wide monitor that nothing will ever fill.

### Composing a control into `PcFieldComponent`

`PcFieldComponent` owns the label, hint and error of a field, and styles any `input`, `select` or `textarea`
below it. A control that is more than one element — a combobox with a popup, say — composes _inside_ it rather
than replacing it: the consumer passes the field's `forId` to the control, which puts that id on the real input,
so the label labels the thing a screen reader lands on. `PcComboboxComponent` is the reference.

Three consequences worth stating. Such a control must not restyle the text input itself, or it will drift from
every other field in the product — the one sanctioned exception is making room for its own furniture, which is
why `PcComboboxComponent` reaches in for a single `padding-inline-end` and nothing else. It is therefore only
supported inside a field — used bare, its input is unstyled, which is a defect in the consumer rather than in
the control.

And because it inherits the field's ordinary input styling, it has to say that it is more than an input. A
combobox that looks exactly like a text box _is_ a text box as far as anyone can tell: a cook clicks it,
nothing happens, and the picker is reported missing. So a composed control carries its own affordance — a
caret, and a pointer gesture that opens it — while leaving keyboard focus alone, since tabbing past a field is
not a request to open anything.

And because the control is projected, no template binding can reach it — so `PcFieldComponent` writes
`aria-describedby` (the hint, then the error) and `aria-required` onto it after each render. Without that the
`*` and the hint are decoration: three consumers had already worked around it by wiring `aria-describedby`
themselves. A consumer's own value is merged rather than replaced, since a control may be described by
something the field knows nothing about.

Marking optionality is the inverse: only required fields carry the `*`, and the convention is stated once per
form rather than on each field. Marking one optional field among a dozen unmarked ones makes the rest read as
required.

### Native form controls and `color-scheme`

`themes.scss` sets `color-scheme` per theme, which is what makes native scrollbars and form controls follow the
theme instead of fighting it. The cost is that any control left unstyled is painted by the browser under that
scheme: an unstyled checkbox in dark mode renders its **unchecked** box as a dark filled square, which reads as
checked at a glance, and it arrives at 13×13 with no author focus ring — under both the 40px target and the
"never by colour alone" rule. A text input escapes this because `PcFieldComponent` already restyles it.

So a control this system offers is drawn, not left to the scheme. Drawing one means `appearance: none`, after
which every state — unchecked, checked, hover, focus, disabled — has to be authored anyway, which is why it
belongs in one library component rather than in each feature's stylesheet. `PcCheckboxComponent` is the
reference: the real input stays in the DOM, focusable and in the accessibility tree, and is only visually
replaced by a box beside it, so keyboard behaviour and what a screen reader announces stay the browser's. Its label is control-sized; a surface read from further away sets `--pc-checkbox-font-size` on the host to a type token.

Because the real input is still there, `name` and `value` make it a control a plain `GET` form submits, which is how
a filters panel narrows a search with JavaScript off. `count` draws a figure at the line's end — the number of
recipes a filter would give — in the muted ink a secondary fact takes; the digits are for the eye and
`countLabel`'s noun is read beside them, so "1,204" is spoken as "1,204 recipes" rather than as a stray number. The
figure is the consumer's to format, and **0 is shown as readily as 1,204**: a filter that would give nothing is an
answer worth seeing, not a value to hide.

`PcChoiceGroupComponent` is the same rule applied to a _set_ of answers, and the shape to reach for whenever a
form asks the cook to choose rather than to type. Two or three short answers that switch a form between modes — the scaling tool's Factor or Yield — take `layout="segmented"`: one joined bar, the picked segment filled, edged and ticked. Not a switch: a switch is on or off, and names only one of two answers. Its options are **tiles**: the whole option is the target,
which is what keeps an option carrying a label, a line about what it means and a sample sentence scannable, and
what gets it past 40px without each feature inventing padding. A picked tile fills `--pc-primary-soft` behind an
teal border and answers the pointer with the interactive card's own lift, so choosing reads as the same
gesture as the rest of the product. It takes one answer or several, and a `max` disables the unpicked rest at
the cap rather than letting a pick disappear.

A single-answer group has no deselect — a radio cannot be unticked by clicking it — so a question that must be
answerable with _no answer_ gives that its own option. The brand questionnaire's "Not sure yet" is one, and it
stands for the empty answer rather than being stored as a choice.

A choice group is a form's answer. Comparing rich alternatives where choosing _does_ something — a studio's
concepts — is `PcOptionCardComponent` instead ("Choosing between options").

### Tabs, anchor navs, and one Save

Tabs switch between alternative views of a thing. The danger in using them for parts of _one_ form that a single Save writes is that a panel nobody clicked can hide unsaved edits and validation errors, leaving a "there are unsaved changes" indicator able to say only that _something_ changed, never where. That danger is answerable, and `RecipeEditorComponent` is the reference for how: its `Edit` area is split into General, Ingredients and Instructions tabs, and

- dirty state and the baseline snapshot are per **form**, never per panel, so the indicator lights for an edit in any tab and one Save writes all of them;
- a field error reveals itself — `revealFirstFieldError()` selects the tab holding the field before scrolling to and focusing it, which it must, because a panel renders its content only once its tab has been selected and keeps it merely `hidden` afterwards;
- panels stay mounted once opened, so no edit is discarded by looking somewhere else.

Without those three, prefer one scrolling surface. Tabs stay the right control for the genuinely separate journeys beside the form (Media, History, Test kitchen, Readiness, Publish), which read a _saved_ recipe.

The recipe's tools are not one of those tabs. Scaling, converting, yield and display, and the four AI requests used to be a tab holding a second tab set of seven; they are now one **Tools** control in the page head that opens the wide drawer beside the recipe, so a scaled recipe or a proposed change is read next to the recipe it was made from and the editor has one level of tabs fewer. What holds for it:

- **It is locked by what locked the tab, and says so in the same words.** Before the first save there is no saved recipe for a tool to read. The control is `aria-disabled`, not `disabled`, so it can still be reached and is described by the line that explains the greyed-out areas, which still names Tools. Unsaved edits do not lock it: each tool says for itself what a dirty form means for it.
- **The drawer opens on the list of tools, then on the tool that was last open.** Choosing a tool puts its name in the drawer's heading and an "All tools" control above it, which takes focus, because the button that was pressed went with the list.
- **A tool is mounted the first time it is chosen and then stays alive, drawer shut or not,** exactly as a visited tab panel does. A request that is running goes on being watched and a proposal nobody has answered is still unanswered on reopening. So closing the drawer accepts nothing, discards nothing and abandons nothing, and asks nothing. While a revision or adaptation request has been sent and not yet answered, the page head says in words that Tools has a request to come back to; it does not claim to know whether that request is still being written, is ready or has failed, which only the tool knows. The two advisory tools return something to read and nothing to decide, so they are never counted.
- **The drawer adds no shortcut.** Applying a calculation still goes through the editor's one handshake — confirmation, the recipe's token, a new version — and an AI change is still a diff reviewed in the tool before anything is written. What an apply did is said inside the drawer as well as on the page, because the page behind an open drawer is inert.

Inside a long surface, a **`PcAnchorNavComponent`** moves a reader between named sections. It is navigation, not a second tablist: every item is tabbable in order with no roving tabindex, and everything it names is present and submitted whether or not it is in view. Render it only when there is something to navigate — two or more sections — and never as an empty shell. The gutter it sits in belongs to the consumer: gate the two-column layout on the nav actually being rendered, or the content itself lands in the nav's track and every field inside it stacks into a narrow strip.
