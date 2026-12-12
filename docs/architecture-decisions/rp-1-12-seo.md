# RP.1.12 SEO Baseline Decisions

Decisions taken while building PantryCooks' SEO baseline (RP.1.12, NF-06): sitemaps, robots rules, canonical URLs,
clean URLs, image rules, and the structured-data helpers later pages will use. They continue the numbering of
[`rp-1-11-print.md`](rp-1-11-print.md). The owner approved the sitemap structure and the canonical rules before
implementation, and chose on one question: indexing is opt-in (PC-172).

Date: 2026-12-11.

| ID | Decision | Status |
| --- | --- | --- |
| PC-169 | Recipes answers its part of the sitemap anonymously, at `/api/v1/sitemaps/recipes`, a page of 50,000 at a time | Decided |
| PC-170 | A sitemap lists published recipes whose canonical page is PantryCooks', each once, under its current slug | Decided |
| PC-171 | One canonical origin, `Seo:CanonicalOrigin`, carried to the browser; `canonicalUrl` decides every canonical URL | Decided |
| PC-172 | Indexing is opt-in, `Seo:Indexing`; off, `robots.txt` asks every crawler to stay out | Decided by the owner |
| PC-173 | A public URL has one clean form, and the SSR host 301s to it | Decided |
| PC-174 | Every public `<img>` binds `alt`, `width` and `height`, held by the page contract | Decided |
| PC-175 | A page's head and its JSON-LD go through shared helpers: `PageHead`, `Article`, `VideoObject` | Decided |

```text
Recipes   GET /api/v1/sitemaps/recipes          { pageSize: 50000, pages: [{ page, lastModified }] }   anonymous
          GET /api/v1/sitemaps/recipes/{page}   { page, entries: [{ slug, lastModified }] }; 404 past the last
Gateway   recipes-sitemaps → Recipes, public-read limit
AppHost   ssr: SSR_CANONICAL_ORIGIN (Seo:CanonicalOrigin), SSR_INDEXING (Seo:Indexing → allow | off)
SSR host  /robots.txt · /sitemap.xml → /sitemaps/pages.xml, /sitemaps/recipes-{n}.xml · 301 to a clean path
Web       core/seo/  canonical.ts · page-head.ts · sitemap.ts · structured-data.ts
          core/public-origin.ts   canonical origin, handed to the browser in TransferState
Contract  public-image: a public <img> binds alt, width and height
```

## PC-169 Recipes answers its part of the sitemap

The sitemap is the SSR host's to write, because it is a public file at the site's root and the host already serves
everything a crawler reads. What goes in it is Recipes': only Recipes knows which recipes are published, from which
source, under which slug. So Recipes answers two anonymous reads:

- `GET /api/v1/sitemaps/recipes`: the page size and every page with its latest change. A crawler reads that date to
  decide whether to fetch the page again.
- `GET /api/v1/sitemaps/recipes/{page}`: one page's recipes, each a slug and a last change. A page past the last one
  is a 404 (`recipes.sitemap_page.not_found`), so a crawler stops asking, and so is page 1 of an empty sitemap.

Three choices behind the shape:

- **Not under `/api/v1/recipes`.** There `sitemap` would be a literal segment beside `{slug}`, and a recipe whose slug
  is `sitemap` would become unreachable. `/api/v1/sitemaps/<content>` is a resource of its own, routed by the gateway
  to the owning service (`recipes-sitemaps`, on the public-read limit); Editorial's articles will be
  `/api/v1/sitemaps/articles`.
- **Anonymous, not an internal route.** The SSR host holds no credential and calls no internal route (PC-157). The
  data is public, the same slugs every recipe page links to.
- **Pages of 50,000**, the sitemap protocol's ceiling for one file. Recipes are ordered by publication date, then by
  id, so a newly published recipe joins the last page and the pages before it keep their recipes. A retired recipe
  shifts the pages after it by one, which crawlers tolerate. Working out the index is one count plus one indexed seek
  per page, so a million recipes are twenty small reads, and no recipe row leaves the database to compute a date. The
  page size is an injectable value (`RecipeSitemapPaging`) so that a test can page by two. Nothing configures it. A
  page whose offset would pass `int`'s range is past the last page and answers 404, rather than wrapping to a negative
  offset (the review).
- **A recipe's `lastModified` is its row's `UpdatedAt`.** That moves on more than a published edit: a test-kitchen
  mark, a confirmed parse or a tag override. Each changes what the public page shows (the Tested badge, a line's
  structure, an allergen label), so the page really has changed and a crawler is right to fetch it again.
- **The index and its pages are separate reads**, so a recipe unpublished between them moves the recipes after it one
  place earlier. A crawler may miss one recipe until its next visit. The sitemap is eventually consistent like the
  rest of the product, and no reader is harmed.

An entry carries a slug and a date and nothing else. The URL is the SSR host's to build on the canonical origin, and a
spec holds the entry to those two fields.

## PC-170 What a sitemap lists

Published recipes whose canonical page is PantryCooks' own: Community, Editorial and CreatorPantry
(`RecipeSources.OwnCanonical`), each under its current slug only. Never listed:

- a draft, a submission, a recipe in review, a hidden or a retired one;
- an imported or AI-adapted copy, even if its row claims to be published (PC-136);
- a retired slug, which still answers with a 301 but is not a URL to index;
- a syndicated PantryPress recipe, whose canonical URL is its source's (`.claude/rules/recipes.md`). A sitemap lists
  only URLs that are their own canonical. CreatorPantry recipes are published *into* PantryCooks (PF-03) and stay
  listed. None of either exists yet.

Each case has a test, written straight to the row where no route can yet reach that state. Only the repository's one
query decides what is listed.

## PC-171 One canonical origin

Until now a canonical URL used the address the page was asked on. That gives a page two canonical URLs as soon as a
deployment answers on `www.` as well as the apex, or on a second hostname. `Seo:CanonicalOrigin` (the AppHost's
setting, `SSR_CANONICAL_ORIGIN` on the SSR host) names the one origin used for every canonical link, `og:url`, absolute
picture URL, JSON-LD URL, sitemap `<loc>` and the printed card's source line. With it unset, as on a local run, the
request's origin is used as before. A value that is not an absolute http(s) URL is ignored, as if unset.

The server hands the origin it used to the browser in `TransferState`, so hydration rewrites the head with the same
URLs. Without that, a page asked for on `www.` would have its canonical link rewritten to `www.` in the browser.
Checked on the built host: the server's HTML and the hydrated page name the same canonical link, `og:url`, JSON-LD URL
and printed source.

`canonicalUrl(path, origin, sourceCanonical)` is the one function that decides:

- the page's own path on the canonical origin, with no query string or fragment, because a filter, a tracking tag or
  a step's anchor does not make a different page;
- the content's source URL when the owning service answers one: a syndicated recipe's, once PantryPress intake
  (PF-02) adds it to the public read. Only an absolute `https:` URL is taken; anything else falls back to the page's
  own address rather than pointing a crawler somewhere odd.

The recipe page passes no source URL today; the read carries none.

## PC-172 Indexing is opt-in

The owner's decision. `Seo:Indexing` is off by default. While it is off, `robots.txt` is `Disallow: /` for every
crawler, so a staging deployment that is reachable from the internet is never indexed by accident. Production turns
it on together with `Seo:CanonicalOrigin`. On, `robots.txt` disallows `/app/`, `/api/`, `/bff/` and `/design-system`,
and names `/sitemap.xml` on the canonical origin.

While indexing is off, two more things hold (the review):

- **Every SSR response carries `X-Robots-Tag: noindex`.** `robots.txt` stops a crawler fetching a page; it does not
  stop a search engine listing a URL it found linked from elsewhere. The header does.
- **The sitemap files are 404s.** A deployment that asks crawlers to stay out does not hand them a list of its pages.

`ApplicationModelTests` holds a clean clone to "off" and to no canonical origin.

## PC-173 One clean form for a public URL

The SSR host answers a `GET` or `HEAD` with a 301 to the clean form before Angular sees the request:

- A trailing slash comes off (`/recipes/traybake/` → `/recipes/traybake`). The home page keeps its `/`.
- A recipe slug in capitals goes to lower case. Recipes only writes lower-case slugs, so the lower-case form either
  is the recipe or 404s like any other slug.
- The query string is kept.

Every backslash becomes a slash, because a browser reads one that way, and leading slashes then collapse to one. So
neither `//elsewhere.example/` nor `/\elsewhere.example/` can become a redirect to another host. The review found the
backslash case; a spec and a raw request to the built host both check it now.

The crawler routes answer outside Angular, so they repeat its host check: a host not on `SSR_ALLOWED_HOSTS`,
forwarded or not, gets a 400, and a forged `Host` never reaches a sitemap. When Recipes does not answer, the sitemap
index or page is a 503 with `Retry-After: 120`, never an empty sitemap: an empty one would tell a crawler every
recipe is gone. Any other name under `/sitemaps/` is a plain-text 404, not an Angular page. Crawler files carry
`Cache-Control: public, max-age=3600`, since they are the same for every visitor (`.claude/rules/gateway.md`). The
SSR host also keeps each good answer from Recipes for ten minutes, never a failure, in a bounded in-process map. A
crawler that reads the index and then every page then costs Recipes one round of reads, not one per file.

The host checks what Recipes answered before writing any of it:

- the page size is at most 50,000;
- the pages are numbered 1 to n, in order;
- a page's answer is the page that was asked for;
- every slug is one Recipes writes;
- every date parses.

Anything else is treated as no answer.

## PC-174 Every public picture binds its alt, width and height

The recipe page's pictures already do (RP.1.10). A new page-contract rule, `public-image`, fails any `<img>` in a
public template that does not bind `alt`, `width` and `height`, written plainly, as a property or as `[attr.…]`. That
keeps the page's space reserved before the picture arrives (CLS), and gives a screen reader and a crawler the
uploader's words. Where there are none, the `alt` is empty. It is never invented from the recipe's title:
`.claude/rules/media.md` forbids describing pixels nobody has looked at, so a title-based alt would be a claim about
the picture made from the recipe alone.

## PC-175 Shared helpers for a page's head and its JSON-LD

`src/app/core/seo/` now holds what every public page needs, so the article (RP.4.4) and video (RP.10.17) pages do not
copy the recipe page:

- **`PageHead`** writes a page's title, description, canonical link, robots, Open Graph and one JSON-LD script with
  the response's nonce, and takes them away when the page goes. The recipe page's `RecipeHead` now only decides what
  to say. The script's id is now the generic `pc-structured-data`, replacing RP.1.10's `pc-recipe-structured-data`.
- **`articleStructuredData()`**: schema.org `Article`, published by PantryCooks. Authors are people or organizations,
  in byline order, linked only to a public profile.
- **`videoStructuredData()`**: schema.org `VideoObject`, or nothing for a video with no captions or no poster frame. A
  video is never published without captions (ED-03), and Google refuses a video without a thumbnail. The duration is
  the server's whole seconds written as `PT{n}S`, which ISO 8601 allows at any size, so the page divides nothing.
- **`serializeStructuredData()`**, `absoluteUrl()` and `SITE_NAME` moved here from the recipe folder unchanged.

The recipe's JSON-LD already carried `recipeCuisine`, `recipeCategory` and `keywords`, which RP.1.6 left to this
prompt; RP.1.10 added them. There is still no `suitableForDiet`, by the owner's decision for RP.1.10 (PC-160).

## Review

`@api-contract-checker` raised two blockers, eight warnings and several confirmations: the privacy filter, paging
stability, the snapshot being additive, the error code's mapping, and no gateway drift. Changed:

- **Blocker: a large page number overflowed.** `(page - 1) * 50000` wrapped in `int` from page 42,951 up, reaching SQL
  as a negative offset. Such a page is now a 404, with tests at page 42,951 and at `int.MaxValue`, over the facade and
  over HTTP.
- **Blocker: an open redirect through a backslash.** `/\elsewhere.example/` cleaned to `/\elsewhere.example`, which a
  browser resolves to another host. Backslashes now become slashes before the collapse (PC-173).
- **With indexing off**, `X-Robots-Tag: noindex` on every response and 404 sitemaps (PC-172).
- **The SSR host caches Recipes' good sitemap answers** for ten minutes.
- **Tighter decoders**: page size, page numbering, the page asked for.
- **A text 404** for any other `/sitemaps/` name.
- **Doc comments put back in order** in `RecipeFacades.cs`.
- **New tests**: a count that fills its last page exactly, and the gateway route matching the bare index path.
- **Recorded**: why `lastModified` is `UpdatedAt`, and that the pages may shift between reads (PC-169).

Left as recorded gaps: a load check of the index at a million rows, and automated tests of `server.ts` itself, which
was probed by hand.

## Known gaps

- **No image sitemap.** The hero picture is in the page's HTML, its JSON-LD and `og:image`, which is how a crawler
  finds it. An `<image:image>` per recipe would mean joining the picture projection for 50,000 rows, and buys
  discovery the page already gives.
- **No `X-Robots-Tag` on the signed-in app or the APIs.** `robots.txt` keeps crawlers out of them, and none of their
  responses is a page anyone links to publicly.
- **The index costs one count plus one offset seek per page.** At a million recipes that is about twenty reads, and
  each offset seek walks up to a million index rows. The SSR host's ten-minute cache and the hour-long
  `Cache-Control` keep this off the hot path, but nobody has load-tested it at a million rows. If it proves slow,
  a keyset boundary table, or one windowed query, replaces the offsets without changing the contract.
- **`server.ts` has no automated tests.** Its builders are specced; the routes, host check, 404 and 503 mapping,
  cache and redirect precedence were probed on the built host against a stand-in Recipes.
- **Hubs, articles, profiles and collections** add their own sitemaps (`/api/v1/sitemaps/<content>`, a file each in
  the index) with their prompts.
- **Not run against a live stack, and no Rich Results or Search Console check.** The routes were tested in Recipes
  and probed on the built SSR host against a stand-in Recipes. Submitting the sitemap needs the registered domain.
