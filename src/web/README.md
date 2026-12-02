# PantryCooks web workspace

The Angular 22 workspace behind both halves of the site. One application, two builds:

| Build | Base href | Output | Hosted by | Routes |
| --- | --- | --- | --- | --- |
| `npm run build:ssr` | `/` | `dist/pantry-cooks/{browser,server}` | `PantryCooks.Ssr` (Node) | `src/app/app.routes.ts` — the public, server-rendered pages |
| `npm run build:app` | `/app/` | `dist/pantry-cooks-app/browser` | `PantryCooks.Web` (.NET) | `src/app/app.routes.app.ts` — the signed-in app |

The two share every component, service and model under `src/app/`; only the route table differs, swapped by the
`build-app` target's `fileReplacements`. The browser reaches both through the gateway and nothing else
(`.claude/rules/gateway.md`).

## Commands

```bash
npm ci
npm run build          # @pantry-cooks/ui, then the app bundle, then the SSR server
npm test               # the page contract, then the library's specs, then the app's — headless
npm run format:check   # prettier over every .ts, .html and .scss in the repository
npm start              # the Angular dev server
```

`aspire run` from the repository root builds this workspace and starts both hosts behind the gateway; see the
root `readme.md`.

## Structure

```text
src/app/
├── core/        session, interceptors, guards, real-time connection   (added by the prompts that need them)
├── shared/      application-level compositions built from @pantry-cooks/ui
├── public/      server-rendered pages: home, recipe, article, hub, search, profile, collection
├── features/    lazy signed-in workflows: pantry, lists, plans, recipe box, submissions, settings, CMS
├── models/      API models aligned with ServiceModels, decoded at the boundary
├── services/    typed BFF/API services — components never inject HttpClient
└── showcase/    the design-system showcase, served at /design-system (noindex)
projects/
└── pantry-cooks-ui/   @pantry-cooks/ui, the one reusable library
scripts/
└── check-page-contract.mjs   fails a page that redraws a library part (run first by `npm test`)
style-paths/           resolves `@use '@pantry-cooks/ui/styles/…'` to the library's source
```

## The design system

`@pantry-cooks/ui` (`projects/pantry-cooks-ui`) is the one reusable library: the logo's palette in a light and a
dark theme, Fredoka over DM Sans (self-hosted), 44px targets, CreatorPantry's ported components and the
PantryCooks parts from the recipe page and search mockups. `DESIGN-SYSTEM.md` is its contract and `CLAUDE.md` the
working rules; `src/app/showcase/` draws every part, in both themes, at `/design-system` on the public site.

The app consumes the library from source: `tsconfig.json` maps `@pantry-cooks/ui` to `public-api.ts`, and
`style-paths/` lets `src/styles.scss` import the foundation by its package name. `npm run build:lib` builds the
package itself (`@angular/build:library`) into `dist/pantry-cooks-ui`, which proves it packages.

Every inline `<style>` and `<script>` in a document carries the response's CSP nonce, which the gateway makes;
see `DESIGN-SYSTEM.md`, "Fonts and the document CSP".

`.claude/rules/frontend.md` and `.claude/rules/design-system.md` are the rules this workspace follows.
