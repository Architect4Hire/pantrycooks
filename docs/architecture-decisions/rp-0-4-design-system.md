# RP.0.4 Design System Decisions

Decisions taken while installing `@pantry-cooks/ui` from CreatorPantry's library, the logo palette and the two
mockups (RP.0.4, NF-07). They extend [`baseline.md`](baseline.md), [`rp-0-2-solution-skeleton.md`](rp-0-2-solution-skeleton.md)
and [`rp-0-3-building-blocks.md`](rp-0-3-building-blocks.md) and continue their numbering. Where the owner chose, the
record says so.

Date: 2026-12-02.

| ID | Decision | Status |
| --- | --- | --- |
| PC-26 | The whole CreatorPantry library is ported, plus the PantryCooks parts | Decided by the owner |
| PC-27 | Fredoka and DM Sans are self-hosted | Decided by the owner |
| PC-28 | The document CSP carries a per-response nonce the gateway makes | Decided by the owner |
| PC-29 | The showcase is a public, server-rendered, `noindex` page | Decided by the owner |
| PC-30 | The library is consumed from source and built with `@angular/build:library` | Decided |

## PC-26 The whole CreatorPantry library is ported, plus the PantryCooks parts

The prompt named eighteen components; the `pantrycooks-design-system` skill's install steps and the RP.0.11
checkpoint ("the showcase renders every design-system component") both mean the whole library. The owner chose the
full port.

- Every CreatorPantry part is renamed `Pc*` / `pc-` / `--pc-` / `data-pc-`, with its specs. The theme mechanism is
  kept exactly: `data-pc-theme`, `PcThemeService`, the print block, tones last.
- The palette is the seed in `.claude/skills/pantrycooks-design-system/references/`, installed unchanged. **No shade
  was adjusted**: every pair `palette.md` lists, and every pair CreatorPantry's `design-system.spec.ts` measured
  (inks on every surface, `-text` on `-soft`, `-on` on the fill, control edges, the focus ring on every surface and
  tint, inside a card in every tone, the featured card), passes in both themes. The pantry-status pairs were added
  to the spec.
- CreatorPantry's tones (pink, purple, blue, orange) become basil, orange, amber and tomato. Its orange was its
  warning colour; here orange is commerce, so every warning — a notice, a status pill, a field's advice, a
  validation summary, a toast's edge, a progress bar — moved to amber (as `--pc-amber-text` where it is text). A
  "stale" status pill and a "moved" diff swatch, which were purple, are neutral.
- Every control's minimum target is `--pc-target-min` (44px), up from 40px; the specs that measured 40 measure 44.
- `PcThemeService` decides nothing on the server: it leaves `data-pc-theme` off, so a server-rendered page is the
  light `:root` until the browser applies the visitor's choice, and storage that throws is no saved choice.
- The illustration set is the rule's (`recipe`, `picture`, `pantry`, `basket`, `article`, `calendar`, `pot`,
  `search`, `sparkle`): CreatorPantry's `post`, `board`, `prompt` and `brand` are gone, and `pantry`, `basket` and
  `pot` are drawn new. `pc-icon` gains `check`, `plus`, `minus`, `timer` and `bookmark`.
- Fifteen PantryCooks parts are new: the fourteen `.claude/rules/design-system.md` lists, plus `pc-avatar`, which the
  prompt named and the rule did not. Each keeps its template and styles in their own files and has a spec for its
  keyboard use and states.
- The two zone-dependent specs (`fakeAsync`) run on Jasmine's clock, because PantryCooks is zoneless.
- `scripts/check-page-contract.mjs` is ported with its tests, scoped to PantryCooks' two route tables, and gains
  `badge` and `kitchen-part` rules so a feature cannot redraw a new part. It starts with no exemptions.

## PC-27 Fredoka and DM Sans are self-hosted

`@fontsource-variable/fredoka` and `@fontsource-variable/dm-sans` (5.3.0) are listed in both builds' `styles`, and the
build copies their `woff2` files into its own output. No visitor's address reaches a font host (NF-09), the recipe
page opens no extra connection (NF-02), and the document CSP's `font-src` is `'self'` alone. The Google Fonts sources
the RP.0.2 policy named are removed. The token stacks name the variable families first and fall back to the system
sans while a face loads (`font-display: swap`).

## PC-28 The document CSP carries a per-response nonce the gateway makes

RP.0.2's policy was `style-src 'self'`, which refuses the `<style>` elements Angular writes for every component, and
`script-src 'self'`, which refuses the event-replay script a server-rendered page carries inline. The owner chose a
nonce over `'unsafe-inline'`.

- **The gateway makes it.** `UseDocumentNonceAtEdge` gives every request a fresh 16-byte nonce, replaces any
  `X-PantryCooks-Csp-Nonce` the caller sent, forwards it upstream, and `UseDocumentSecurityHeaders` names it in the
  policy (`EdgeHardening.DocumentContentSecurityPolicyFor`). The policy stays the gateway's, in one place.
- **The SSR host** takes the header when it is well formed (or makes its own when reached directly) and passes it as
  the request context; `provideServerCspNonce` provides it as `CSP_NONCE`, so Angular puts it on every `<style>` and
  on the bootstrap script, and gives it to the one script the build writes into `index.html` itself, the
  event-dispatch contract, just before serialization. `AppComponent` writes it to `<pc-root ngCspNonce>` for the
  styles Angular adds in the browser later.
- **The web host** does the same for the signed-in shell: `SpaShell` writes `ngCspNonce` onto `<pc-root>` per
  response, so `index.html` is never served as a static file and never cached.
- **Style attributes are allowed inline** (`style-src-attr 'unsafe-inline'`), and only they. A nonce cannot name an
  attribute, and a server-rendered page carries the ones Angular's style bindings wrote (a bar's width), which
  hydration does not write again. An attribute styles one element and holds no selector, so it cannot read the page
  the way an injected style element can. `style-src-elem` and `script-src` have no `'unsafe-inline'`.
- **Critical-CSS inlining is off** in both production builds: it writes an inline `onload` handler, which no nonce
  allows.
- `object-src 'none'` is added.

Consequence: a nonce makes every document response unique, so a public page cannot be cached at a shared layer with
this policy. The prompt that first caches public pages designs the hash-based alternative.

## PC-29 The showcase is a public, server-rendered, `noindex` page

`/design-system`, in the public route table, so every part renders on the server before it hydrates — which is the
design system's own SSR check — and in the browser after. The page marks itself `noindex, nofollow`; nothing on it is
personal or fetched. It is outside the page contract, because it sets every area's tone and draws every state side
by side, which no page may. Its spec fails when a component `@pantry-cooks/ui` exports has no example on it.

## PC-30 The library is consumed from source and built with `@angular/build:library`

The app maps `@pantry-cooks/ui` to `public-api.ts` (as CreatorPantry does), and `style-paths/` forwards
`@use '@pantry-cooks/ui/styles/…'` to the library's source, so `src/styles.scss` imports the foundation by the
package name `.claude/rules/design-system.md` prescribes and would not change for an installed package.
`npm run build:lib` builds the package with `@angular/build:library` — the Angular 22 builder that replaces the
deprecated `ng-packagr` one — whose entry point is the package's `exports["."]`. `npm run build` is now library,
then the signed-in bundle, then SSR.

## Known gaps

- **No Angular dev-server resource in the AppHost.** RP.0.2 deferred it to RP.0.4. The AppHost's tests hold the
  gateway as the only externally reachable resource, and a dev server reached through the gateway needs its own
  routing design. Until a prompt makes it, UI work uses `npm start` in `src/web` and the showcase.
- **Comments that explain a rule by CreatorPantry's history** (DAM, Image Studio, My Week) remain in the ported
  sources and in `DESIGN-SYSTEM.md`; the rules hold as written, and the examples are replaced as PantryCooks' own
  pages arrive.
- **No `ConfirmService` yet.** The skill's SweetAlert2 wrapper is the application's, not the library's, and arrives
  with the first page that confirms anything.
- **The signed-in shell and its page frame** (one gutter, one width, the route's tone) arrive with the first signed-in
  page; until then the page contract's `frame` rule still holds signed-in pages to not framing themselves.
