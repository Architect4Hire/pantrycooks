# Angular Frontend

The Angular 22 workspace lives at `src/web/`. Its reusable package is `@pantry-cooks/ui` in
`src/web/projects/pantry-cooks-ui`. The application has two halves: public pages rendered on the server by
`PantryCooks.Ssr`, and the signed-in app under `/app/**` rendered in the browser and served by `PantryCooks.Web`.

## Architecture

- Standalone components only; do not introduce NgModules.
- Strict TypeScript and strict templates remain enabled.
- Signals handle local/derived state; RxJS handles asynchronous streams and interop.
- Every reusable component uses `ChangeDetectionStrategy.OnPush`.
- Typed API services own HTTP; components never inject `HttpClient`.
- Feature code imports public exports from `@pantry-cooks/ui` and never deep-imports library internals.
- Domain-neutral reusable UI goes into the library. Recipe, pantry, list, plan, community, grocery and AI workflows
  stay in feature folders.
- Code that runs during SSR never touches `window`, `document`, storage or browser-only observers without a platform
  check (`.claude/rules/seo-ssr.md`).

## Application structure

- `src/app/core/`: session, interceptors, guards, real-time connection, singleton infrastructure.
- `src/app/shared/`: application-level compositions built from `@pantry-cooks/ui`; not a second primitive library.
- `src/app/public/`: server-rendered pages — home, recipe, article, hub, search, profile, contributor, collection.
- `src/app/features/`: lazy signed-in workflows — pantry, lists, plans, recipe box, submissions, settings,
  moderation, editorial CMS.
- `src/app/models/`: API models aligned with ServiceModels, decoded at the boundary.
- `src/app/services/`: typed BFF/API services.
- `src/app/showcase/`: the design-system showcase.

## Data and errors

- The browser calls relative BFF routes with credentials; no direct internal API URLs.
- Every data surface has loading, empty, degraded, error and success states.
- Preserve unsaved edits through recoverable errors and navigation warnings.
- The browser does no domain arithmetic: scaling, unit conversion, pantry match, list merging, totals and prices are
  the server's; the page formats them.
- Personal panels on a public page (pantry match, save, plan, list) hydrate after render from BFF calls, and say
  nothing personal in the server HTML.
- Shared lists and the pantry subscribe to the household's real-time channel; a change made elsewhere appears without
  a reload, and an offline edit is queued and merged on reconnect.
- A routed page is one of three shapes — library, detail or flow — and draws no header, gutter, grid, facts list,
  step list, chip or sliding panel of its own. `scripts/check-page-contract.mjs` fails `npm test` when one does; an
  exemption is a listed path with a reason in that script, and a check is never loosened to let a page through.
- The site frame (`SiteFrameComponent`, `src/app/core/frame/`, the layout route of both halves) owns the header, the
  footer, the one gutter (`--pc-page-gutter`), the page width and the space between a page's blocks; a routed
  component that sets `padding` or `max-width` on its `:host` is a defect. A page that needs another width asks with
  `data: { pageWidth: 'reading' | 'wide' }` on its route. A public page's sections frame themselves from the
  `--pc-public-*` tokens, which are the app's gutter and widths under public names. A full-screen flow asks with
  `data: { frame: 'focus' }` (cook mode, RP.2.3): no header, footer or skip link in either half, and its tone honoured
  in the public half too.
- The frame owns an area's tone: a route declares `data: { tone: 'basil' | 'orange' | 'amber' | 'tomato' }`
  (Pantry, Shopping list and grocery, Meal plan, Cook mode) and the frame sets `data-pc-tone`. A feature that sets
  `data-pc-tone` or declares a `--pc-tone*` is a defect.

## Page shapes in PantryCooks

- **Recipe page** is a detail page: hero with facts and actions, the pantry match banner, then ingredients
  (servings stepper, US/metric, check rows with pantry status) beside the method (numbered steps with timer buttons),
  then, where our own kitchen has cooked it, a "From our test kitchen" card with the tester's notes (RP.4.2), the
  diet and allergen labels, a "Where to buy" card of affiliate links where any are for what the recipe uses (RP.4.6),
  at most two ads — after "About this recipe" and at the foot of the column (RP.4.7) — and reviews and what cooks made (RP.3.8: the count, and a `ul[pcCardGrid]` of passed
  check-ins, each picture opening in `pc-lightbox`); a right rail holds "Your rating", "I made this", **"This week's dinners"** — seven `pc-plan-day` rows and a drawer
  that plans this recipe into a day and a meal, at the count and in the units on screen (MP-01, RP.5.8), a dinner the
  household is not cooking reading as what it is (RP.5.9) — the shopping list and "Use it up". `index.html` in the mockups is the reference.
- **Search** is a library: the large search field and suggestions, a filters panel (pantry switch, ingredient tokens,
  time, diet, allergens, cuisine, course, equipment, difficulty), active filter tokens, sort, a `ul[pcCardGrid]` of
  `pc-recipe-card`, and "Show more". Every facet value carries the count the server worked out for it, 0 included; the
  panel is a plain GET form, so it narrows the results with JavaScript off. `search.html` is the reference.
- **Pantry, lists and the recipe box** are libraries; a **shopping list** groups `pc-check-row`s by aisle with the
  cart action at its foot. Each of a household's lists is at `/app/households/{slug}/shopping-lists/{listId}` (RP.5.5), and
  `…/shopping-list` opens the first at its own address; a "List" `pc-menu-select` above it chooses, makes, renames and
  deletes lists, a delete asking first in a drawer (PC-438, PC-440). A list is a `pc-aisle-group` for each aisle the server
  answers, in its order, each holding a ruled list (RP.5.4); each line with its amount and the recipe it came from,
  ticked off at once and put back if the server refuses (RP.5.2, PC-419). A "Shopping at" `pc-menu-select` chooses the
  store, and a drawer orders a store's aisles with a move-up and a move-down button each, the focus staying on the
  button pressed (PC-434).
  The same ingredient from several recipes is one row with the server's total, "about" where the server says so, and
  each recipe beside the amount it asked for; a press sends the row's line ids (RP.5.3, PC-425, PC-426).
  Under the menus, "Add to the list" takes anything typed, food or not, and Add or Enter puts the words on as written;
  Catalog's ingredients the words begin are offered beneath as "Add as Milk" buttons, which go the moment the words
  change, and only a press on one sends an ingredient (SL-07, RP.5.6, PC-445).
  A list is **live** (SL-06, RP.5.7): the page watches the household it is on over `HouseholdLiveService`
  (`core/household/`), gathers a flurry of notices into one re-read, and draws the server's answer; each row says who put
  it there, and a sentence of its own says who changed the list — never about its own cook's write. A browser that cannot
  hold the connection open loses the liveness and nothing else.
  The recipe page's "Shopping list" card adds the recipe in a drawer, every line ticked but the optional ones, with an
  "Add to" choice of every list, grouped by household, starting on the one used last on that browser (PC-416, PC-441).
- **A cook's profile** is a detail page about one person (RP.3.9): the page head with their picture, their name and
  the sentence they wrote, a facts strip of what they have made public, then their recipes, their reviews and their
  check-ins as sections, and the areas collections and badges will fill. Only what a moderator passed, and only
  content that is already public elsewhere.
- **Households** (AC-02, RP.5.1): `/app/households` is a library of the households this account is in; one household is a
  detail page at reading width — its people, the owner's invitations, the way out — where a change that takes somebody out,
  hands over or leaves asks first, in place; and `/app/households/join`, where an invitation's link leads, is a flow of one
  step. That page has no guard and holds the token in memory, so the token is never in an address a server is sent.
- **Meal plan** is a library of days (MP-01, RP.5.8): `/app/households/{slug}/meal-plan` opens the Monday the cook is
  in at its own address, `…/meal-plans/{weekStart}` is one week, and the week is seven `pc-topic-card`s in a
  `ul[pcCardGrid]`, each holding breakfast, lunch, dinner and snack as a ruled list, today's the page's one `featured`
  card. A planned recipe links to it, says the count it is planned for and who planned it, and carries **Move** — a
  drawer picking a day and a meal, never a drag (PC-460) — and a remove. A meal with nothing planned in it carries one
  `pc-menu-select` instead — Nothing planned, Eating out, Skipped (MP-13, RP.5.9, PC-468) — named for the meal it is
  about; a meal that holds recipes carries none, because taking them out comes first (PC-466). The week's own words are
  the server's (PC-463). One action builds the week into a shopping list, picking which list in a drawer and saying what
  the build came to in the server's own figures (MP-02, RP.5.10). It is live on the household's own connection
  (RP.5.7). Plan generation is a flow (MP-04).
- **Cook mode** is a full-screen flow: one step per screen, large type, wake lock, timers, no ads.
- **An article** (`/articles/:slug`, RP.4.4) is a detail page at reading width: the page head with the title and the
  standfirst, the names under it (each a link only where that contributor's page is published), then the blocks the
  desk built it out of — a heading, prose, a list, an aside, and a `pc-recipe-card` for each recipe it embeds, whose
  title, rating and picture are read from Search when the page renders and never copied into the article. A card
  Search did not answer for is left out rather than drawn as a gap.
- **The affiliate links** (`/app/admin/commerce/affiliate-links`, RP.4.6) are a library: the products recipes and articles
  link to, each with what it is for, its shop and whether recipes show it, and a link in a drawer. Any desk role reads it;
  only an editor is offered a change, which the server says.
- **One article on the desk** (`/app/admin/cms/articles/:id`, RP.4.4) is a flow at reading width: its head, then its
  blocks, each added, written, moved and removed in place, and a recipe picked from Search's own search. Its byline
  and every move through the workflow are the desk's own (`/app/admin/cms`), because there is one state machine and
  one place each is set.
- **A contributor's page** (`/contributors/:slug`, RP.4.3) is a detail page about one person the editorial desk
  credits: the page head with their name and the sentence under it, `pc-avatar`'s initials beside where they come
  from, their own site where they have one, and an area their articles will fill. It exists only while the desk has
  published it; every byline to a page that is not published carries the name without a link, which the server says.
- **The desk's contributors** (`/app/admin/cms/contributors`, RP.4.3) are a library: the pages whose names go under a
  piece's title, with a page in a drawer. A piece's byline is picked in the desk's own drawer — a `pc-combobox` of
  contributors and the chosen names as removable `pc-token-chip`s — and sent with that piece's Save.
- **The test kitchen** (`/app/admin/cms/test-kitchen`, RP.4.2) is a library of verdicts: the recipes our own kitchen
  has cooked, with the date and what it found. Finding a recipe by the address on its page, and recording the notes,
  open a drawer. A verdict has no page of its own, being a fact about a recipe's page.
- **Recipe submission** and **onboarding** are flows.
- An edit to the record on screen that is not part of the page's own form opens in `PcDrawerComponent`; a yes/no is
  `ConfirmService`.

## Generated content

AI output is identified with `pc-generated-label` (or `pc-generated` around output with no edge of its own) and stays
editable until accepted; never a badge or sentence of a feature's own.

## Affiliate links

A link the site is paid for is `pc-affiliate-links` (`src/app/shared/affiliate-links/`), which draws its disclosure in the
same card; a feature draws none of its own (GR-09, RP.4.6, `.claude/rules/commerce.md`).

## Ads

A display ad is `pc-ad-slot` (`src/app/shared/ad-slot/`), the only template with an `<iframe>`, placed by the recipe page and
the article page alone from the slots the server answered (MN-01, RP.4.7, `.claude/rules/commerce.md`, "Ads").

## Styling and accessibility

- Import `tokens.scss`, `themes.scss` and `global.scss` once and in that order.
- Stylesheets are SCSS. Design tokens stay `--pc-*` custom properties, never Sass variables, because the theme switches
  at runtime through `data-pc-theme`.
- Use semantic `--pc-*` tokens; literal colours in feature code are defects. Pantry status uses `--pc-status-*` only.
- Preserve visible focus, semantic HTML, accessible names, adjacent field errors, and status conveyed by more than
  colour.
- Target WCAG 2.2 AA, **44px** minimum touch targets (cooks have wet hands), 200% zoom, narrow layouts and reduced
  motion.
- Use `async`, signals or `takeUntilDestroyed`; no unmanaged subscriptions. Never use `any`; decode unknown data at
  boundaries.

## Verification

From `src/web/`, run `npm ci`, `npm run build` (library, browser app and SSR) and `npm test`. `npm test` runs the
page-contract check before the specs; `npm run check:page-contract` runs it alone. `npm run format:check` fails on
any `.ts`, `.html` or `.scss` file Prettier would change. Public UI changes also update the showcase, `README.md`,
`DESIGN-SYSTEM.md` and `projects/pantry-cooks-ui/src/public-api.ts`. Public page changes report a Lighthouse run
(`.claude/rules/seo-ssr.md`).
