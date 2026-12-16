# Public Pages: SSR, SEO and Performance

Public pages are how most people find PantryCooks. They are server-rendered, crawlable and fast.

## Rendering

- Public routes (home, recipe, article, hub, search, profile, collection) render in the Angular SSR host
  (`PantryCooks.Ssr`) behind the gateway, which forwards no cookie or identity header (`.claude/rules/gateway.md`).
- The SSR host reads public data from the owning services' anonymous public APIs by service discovery (Recipes,
  Community, Editorial, Search), in parallel, with a timeout each. A section whose service is slow renders a
  placeholder rather than failing the page; the recipe itself (Recipes) is the one required read.
- SSR renders **only public content**. Anything personal — pantry match, saved state, plan and list panels, "for you"
  — renders as a signed-out placeholder on the server and hydrates in the browser from BFF calls.
- A public page reads with JavaScript off: title, ingredients, method and reviews are in the server HTML.
- The signed-in app (`/app/**`) stays client-rendered from `PantryCooks.Web`.
- Never use `window`, `document` or `localStorage` outside a platform check; SSR-unsafe code breaks the render.

## Structured data and URLs

- Every recipe page carries schema.org `Recipe` JSON-LD (with `aggregateRating`, `recipeIngredient`,
  `recipeInstructions`, times, yield, nutrition when present); articles carry `Article`, videos `VideoObject`, and a
  cook's profile carries `ProfilePage` whose `mainEntity` is the `Person` it is about — the name, the sentence and
  the picture a moderator passed, and nothing a reader of the page is not told (RP.3.9).
  Validate with Google's Rich Results test in the change that alters them.
- Slugs are stable; renames redirect (301). Every page has one canonical URL; syndicated recipes point at the source.
  A canonical URL is `canonicalUrl()`'s (`src/app/core/seo/`): the page's path on `Seo:CanonicalOrigin`, with no
  query string or fragment, or the source's URL when the owning service answers one (RP.1.12).
- A public URL has one clean form: the SSR host 301s a trailing slash and a recipe slug in capitals to it.
- Sitemaps list published, visible content only. Drafts, hidden items, private recipes, imported and AI-adapted
  recipes and private profiles are never in a sitemap and carry `noindex` if reachable at all. **Not yet true for
  profiles:** RP.3.9 ships the page and its canonical URL, and no sitemap route lists profiles; the prompt that adds
  one answers it from Community, as each owning service answers its own part. A sitemap lists only
  URLs that are their own canonical, so a syndicated recipe is not in ours. Each owning service answers its part of
  the sitemap anonymously (`/api/v1/sitemaps/<content>`), and the SSR host writes the files (RP.1.12). The pages
  sitemap holds the home page, the browse page and every category hub that has recipes, read from Search's own hub
  list rather than a sitemap route of its own, because the browse page reads the same list (RP.1.18, PC-216); a hub
  with no recipes is left out and says `noindex` itself.
- Indexing is opt-in: until a deployment sets `Seo:Indexing`, `robots.txt` asks every crawler to stay out, every SSR
  response carries `X-Robots-Tag: noindex`, and the sitemap files are 404s.
- Hubs carry unique landing copy, never a bare list.
- Images have alt text from known facts, explicit dimensions and responsive sources. The page contract's
  `public-image` rule fails a public `<img>` that does not bind `alt`, `width` and `height`.
- A page's head is written through `PageHead`, and its JSON-LD through the builders beside it (`Article`,
  `VideoObject`), never a script of a page's own.

## Performance budget

- Recipe pages meet Core Web Vitals "good" on mid-range mobile **with ads on**: LCP < 2.5 s, INP < 200 ms,
  CLS < 0.1. Ad slots and images reserve their space.
- Search answers in under 300 ms at p95 on a 1M-recipe index; the load test runs on a schedule
  (`src/Services/Search/PantryCooks.Search.Load`, `.github/workflows/search-load.yml`, RP.1.14), never on a push or a
  pull request. A change to the index's settings, its documents or its synonyms is run against it by hand — the
  workflow's manual run, or the harness on a local engine — and against the relevance fixtures, before it is merged.
- A change to a public page reports Lighthouse figures before and after; `@seo-performance-reviewer` reviews it.
