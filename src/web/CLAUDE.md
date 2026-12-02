# Claude Code instructions — PantryCooks web workspace

Read `README.md` and `DESIGN-SYSTEM.md` before changing UI code. The rules that govern this workspace are
`.claude/rules/frontend.md`, `.claude/rules/design-system.md` and `.claude/rules/seo-ssr.md`; the workflow is the
`pantrycooks-design-system` and `new-component` skills.

## Non-negotiable architecture

- Angular 22 standalone components, zoneless; do not introduce NgModules or zone.js.
- Signals for local and derived state; RxJS for asynchronous streams and interop.
- `ChangeDetectionStrategy.OnPush` on every reusable component.
- Strict TypeScript and strict templates stay enabled.
- Reusable, domain-neutral UI lives in `projects/pantry-cooks-ui`; recipe, pantry, list, plan, community, grocery
  and AI workflows live in `src/app/public/` and `src/app/features/`.
- Import from `@pantry-cooks/ui`; never deep-import `projects/pantry-cooks-ui/src/lib`.
- Use semantic `--pc-*` tokens. No literal colours in feature code; pantry status is `--pc-status-*`, through the
  library's parts.
- Components never inject `HttpClient`; typed services own HTTP. The browser does no domain arithmetic.
- Code that runs during SSR touches no browser-only API without a platform check.
- No inline `<style>`, `<script>` or `on…=` handler of a feature's own: the document CSP carries a nonce
  (`DESIGN-SYSTEM.md`, "Fonts and the document CSP").

## Before editing

1. For a routed page, or anything on one, say which of the three shapes the page is — library, detail or flow
   (`DESIGN-SYSTEM.md`, "Composing a page") — before anything else.
2. Identify whether the request is a token, primitive, component, pattern, or feature composition.
3. Search `projects/pantry-cooks-ui/src/public-api.ts` and the showcase for an existing part before creating one.
4. State the accessibility semantics and every interactive state.
5. Make the smallest coherent change.

## Definition of done

- `npm run build` succeeds: the library, the signed-in bundle and the SSR build.
- `npm test` passes, including `scripts/check-page-contract.mjs`, with no new exemption.
- `npm run format:check` is clean.
- Public API exports are intentional, and `.claude/rules/design-system.md`'s list matches `public-api.ts`.
- Inputs and outputs are typed; targets are at least 44px.
- Light and dark themes both work, and `design-system.spec.ts` still measures every colour pair.
- Keyboard and focus behaviour are verified.
- Empty, loading, error, disabled and long-content states are considered.
- The showcase (`src/app/showcase/`, served at `/design-system`) shows any new or changed part, and its spec still
  finds every exported component on it.
