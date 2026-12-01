---
name: add-ssr-page
description: Add or change a public, server-rendered PantryCooks page (recipe, article, hub, search, profile, collection) with structured data and a performance budget.
---

# Add a Public SSR Page

Read `.claude/rules/seo-ssr.md`, `.claude/rules/gateway.md` and `src/web/DESIGN-SYSTEM.md` first.

1. Say which page shape it is (library, detail or flow) and confirm the route is public and served by
   `PantryCooks.Ssr` through the gateway.
2. Render only public content on the server. Personal panels (pantry match, save, plan, list) render as signed-out
   placeholders and hydrate in the browser through typed BFF services.
3. Guard every browser-only API (`window`, `document`, storage, `IntersectionObserver`) with a platform check.
4. Add the page's schema.org JSON-LD, canonical URL, Open Graph tags and sitemap entry; exclude drafts, hidden and
   private content and mark anything reachable but private `noindex`.
5. Reserve space for images and ad slots; lazy-load below the fold; keep the page readable with JavaScript off.
6. Build from `@pantry-cooks/ui` parts only (`.claude/rules/design-system.md`).
7. Verify with Google's Rich Results test, a Lighthouse run on a mid-range mobile profile (LCP, INP, CLS) with ads on,
   and a JavaScript-off render.
8. Run `@seo-performance-reviewer` and `@design-review`.
