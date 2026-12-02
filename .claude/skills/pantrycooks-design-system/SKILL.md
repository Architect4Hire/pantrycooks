---
name: pantrycooks-design-system
description: Build or modify the PantryCooks Angular 22 design system (@pantry-cooks/ui) — tokens from the logo palette, light and dark themes, components from the mockups, patterns, and showcase.
---

# PantryCooks Design-System Workflow

Read `src/web/README.md`, `src/web/DESIGN-SYSTEM.md`, `src/web/CLAUDE.md`, the library `public-api.ts`, and current semantic tokens before changing UI.

## Current foundation

The reusable package is `@pantry-cooks/ui` at `src/web/projects/pantry-cooks-ui`. Read what it already exports from
`public-api.ts`, with one line on each in `.claude/rules/design-system.md`. Reuse or compose what is there before
adding anything.

## Installing the design system (RP.0.4, done)

When the library does not exist yet, build it this way:

1. Port CreatorPantry's `@creator-pantry/ui` structure (styles, components, showcase, page-contract script),
   renaming `cp-`/`Cp`/`--cp-`/`data-cp-` to `pc-`/`Pc`/`--pc-`/`data-pc-` and `@creator-pantry/ui` to
   `@pantry-cooks/ui`. Keep its theme mechanism exactly: `data-pc-theme`, `PcThemeService`, the print block, tones last.
2. Install `references/tokens.scss` and `references/themes.scss` as the library's `tokens.scss` and `themes.scss`.
   They replace CreatorPantry's palette entirely; nothing evergreen, pink, purple or blue survives.
3. Change the tone names to `basil | orange | amber | tomato` everywhere they are typed (route data, the page-contract
   `tone` rule, `PcBadgeComponent` variants, the showcase).
4. Raise every control's minimum target to `--pc-target-min` (44px).
5. Build the PantryCooks parts listed in `.claude/rules/design-system.md` from `index.html` and `search.html`.
6. Add `design-system.spec.ts` contrast checks for every pair in `references/palette.md`, in both themes and in every
   tone, and keep `palette.md` in step.
7. Write `src/web/DESIGN-SYSTEM.md` from CreatorPantry's, replacing its visual direction with the logo's
   (`.claude/rules/design-system.md`, "Visual contract").

## Confirmations use SweetAlert2, not `PcDialogComponent`

A **confirmation** — a question with two answers, one of which loses work the user cannot get back — goes through `ConfirmService` (`src/web/src/app/core/confirm.service.ts`), which wraps [SweetAlert2](https://sweetalert2.github.io/). Do not hand-build a confirm dialog and do not use `PcDialogComponent` for one.

- **`ConfirmService` is the only place `sweetalert2` may be imported.** Components inject the service, so the dependency stays swappable and every confirmation is stubbable in a test without rendering a modal.
- **`PcDialogComponent` remains correct for a modal that _hosts_ something** — a form, a picker, projected content with its own validation and focus order. The household-creation dialog is the reference example.
- **The package belongs to the application, never to the library.** `sweetalert2` is a dependency of `src/web` and is used only under `src/app`. Adding a runtime dependency to `projects/pantry-cooks-ui` would force it on every consumer of `@pantry-cooks/ui`.
- **Styling is in `src/web/src/styles.scss`, against `--pc-*` tokens**, applied through the `pc-swal*` `customClass` names with `buttonsStyling: false`. SweetAlert2 renders into `<body>`, outside Angular's style encapsulation, so this cannot live in a component stylesheet — and without it a confirmation arrives in SweetAlert2's own palette and ignores dark mode. This is the one sanctioned exception to "style components with tokens in their own stylesheet"; it is not licence for a second token vocabulary.
- **Dismissing means "stay".** Escape, the backdrop and a programmatic close all resolve `false`, and the cancelling button holds focus so a reflexive Enter cannot discard work.
- **A browser close, refresh or full navigation cannot be confirmed by any library.** The browser shows its own message. That path stays a `beforeunload` listener; the two are not interchangeable.

## Workflow

1. If the work is a routed page, or sits on one, say which of the three shapes that page is before anything else — library, detail or flow (`src/web/DESIGN-SYSTEM.md`, "Composing a page"). A page that fits none is a question to raise, not a fourth shape to draw.
2. Classify the request as token, primitive, reusable component, product pattern, or feature composition.
3. Search `public-api.ts`, component source, and the showcase for existing behavior.
4. Decide whether the work is domain-neutral enough for the library. Recipe, pantry, list, plan and community workflow code stays in `src/web/src/app/features/` or `src/app/public/`.
5. Define the contract first: selector, typed signal inputs/outputs, projected regions, ARIA semantics, states, responsive behavior, and theme behavior.
6. Prefer composition over adding variants to a low-level component.
7. Implement standalone Angular 22 with strict templates and `OnPush`.
8. Style with semantic `--pc-*` tokens only. A new semantic intent is added to both light and dark themes.
9. Export intentional public components from `projects/pantry-cooks-ui/src/public-api.ts`.
10. Add or update a realistic PantryCooks showcase example in `src/web/src/app/showcase/` (a real recipe, a pantry with mixed statuses, a shared list).
11. Verify server-side rendering (no browser API during SSR), keyboard operation, visible focus, screen-reader naming, 200% zoom, long text, narrow layout, light/dark themes, reduced motion, and empty/error/disabled states.
12. From `src/web/`, run `npm run build` and `npm test`. `npm test` runs `scripts/check-page-contract.mjs` first; a part the library gains is a part that check should stop features redrawing, so add its rule there in the same change, and fix a page it objects to rather than exempting it.
13. Update `src/web/README.md` and `src/web/DESIGN-SYSTEM.md` for public API or visual-contract changes.

Never deep-import library internals, place API calls or recipe business logic in the library, create a second token vocabulary, or commit `dist/`/`node_modules/`.
