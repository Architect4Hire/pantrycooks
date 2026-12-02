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
npm run build          # app bundle, then the SSR server (RP.0.4 adds the library build ahead of both)
npm test               # specs, headless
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
└── showcase/    the design-system showcase                            (RP.0.4)
projects/
└── pantry-cooks-ui/   @pantry-cooks/ui, the one reusable library      (RP.0.4)
```

`.claude/rules/frontend.md` and `.claude/rules/design-system.md` are the rules this workspace follows.
