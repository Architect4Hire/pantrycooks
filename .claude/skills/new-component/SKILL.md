---
name: new-component
description: Add an Angular 22 PantryCooks component using the installed @pantry-cooks/ui package and exact repository paths.
---

# Add an Angular Component

1. If this is a routed page, say which of the three shapes it is before anything else — library, detail or flow (`src/web/DESIGN-SYSTEM.md`, "Composing a page") — and build it in that shape's order from that shape's parts. A page that fits none is a question to raise, not a fourth shape to draw. A component that is not a page says which shape it sits in and which slot.
2. Read `src/web/DESIGN-SYSTEM.md` and inspect `projects/pantry-cooks-ui/src/public-api.ts` plus existing components.
3. Classify the work. Domain-neutral reusable UI belongs in `src/web/projects/pantry-cooks-ui/src/lib/components/`; feature compositions belong in `src/web/src/app/features/`.
4. Reuse what `public-api.ts` exports before drawing anything; `.claude/rules/design-system.md` has one line on each. A page head, a card grid, a facts list, a toolbar field, a step list, a chip and a sliding panel all exist already, and so do the `.pc-muted` and `.pc-actions` utilities.
5. Define selector, typed signal inputs/outputs, projected content, ARIA behavior, states, responsive behavior, and theme behavior before implementation.
6. Use a standalone `pc-` component, strict templates, `OnPush`, semantic HTML, and accessible names.
7. Feature components use typed services/models and never inject `HttpClient` directly.
8. Use semantic `--pc-*` tokens only. If an intent is missing, update both themes rather than hard-coding a color.
9. Add the public export only when the component belongs to the reusable library.
10. Add a showcase example and tests for behavior/accessibility.
11. Verify server-side rendering (no browser API during SSR), light/dark themes, 44px targets, keyboard/focus, 200% zoom, long text, narrow layout, reduced motion, and empty/error/disabled states.
12. Run `npm run build` and `npm test` from `src/web/`, then run `@design-review`. `npm test` runs `scripts/check-page-contract.mjs` first; when it objects, fix the page rather than adding an exemption.

AI proposal components distinguish the source recipe from the generated variant and expose Compare, Edit, Accept and Discard. Pantry, list and plan components render the server's match and totals and never compute them. Media components expose processing/error, selection, rights and alt-text state.
