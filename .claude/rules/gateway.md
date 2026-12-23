# Gateway and Browser Boundary

The browser reaches everything through `PantryCooks.Gateway`. The SPA must not call the internal API or the SSR host
directly.

## Routing

- **Public pages** (home, recipes, articles, hubs, search, profiles, collections) route to the Angular SSR host
  (`PantryCooks.Ssr`). The gateway forwards **no** cookie, `Authorization` or identity header to it.
- **Crawler files** (`/robots.txt`, `/sitemap.xml`, `/sitemaps/*.xml`) are the SSR host's, through the same catch-all
  as the public pages (RP.1.12). They are identical for every visitor, so a shared cache may hold them.
- **The signed-in app** (`/app/**`: pantry, lists, plans, recipe box, settings, moderation, CMS) is served as the
  client-rendered bundle by `PantryCooks.Web`.
- **API calls** (`/api/v1/**`) go to the **owning service** by path, with a gateway-signed token for that service
  attached. The route table is the service catalog's: `/api/v1/recipes`, `/api/v1/admin/recipes` (RP.1.2),
  `/api/v1/sitemaps/recipes` (RP.1.12, on the public-read limit),
  `/api/v1/me/recipe-box`, `/api/v1/me/submissions` (RP.3.5, the account's own recipes and the parse preview the
  guided form draws, and RP.3.6's `…/{id}/ai-help`, where a member asks for their own draft to be read over and
  accepts or puts aside what a model proposed), `/api/v1/admin/recipes/audit` (RP.3.1, `PlatformAdmin`'s read of this
  service's admin audit log) → Recipes;
  `/api/v1/search/recipes`, `/api/v1/search/home` (RP.1.17, the home feed) and `/api/v1/search/hubs` (RP.1.18, the
  category hubs and one of them) → Search (RP.1.13, all on the public-read limit); `/api/v1/catalog`, `/api/v1/admin/catalog` (including `/audit`, RP.3.1) → Catalog (RP.0.9); `/api/v1/admin/moderation` (RP.3.2, the moderators' queue), `/api/v1/me/moderation` (RP.3.5, an author's read of
  what was decided about their own submissions, and the one place the moderator's words reach them — a decision
  carries none on the wire, PC-257, PC-305), `/api/v1/reviews` (RP.3.7, a recipe's ratings and its published
  reviews, anonymous and on the public-read limit, which the recipe page renders from), `/api/v1/me/reviews`
  (RP.3.7, the account's own rating of a recipe, on the account limit), `/api/v1/made-its` (RP.3.8, a recipe's
  "I made it" figures and its gallery, anonymous and on the public-read limit, which the recipe page renders from),
  `/api/v1/me/made-its` (RP.3.8, the account's own check-in of a recipe for today, on the account limit) and
  `/api/v1/profiles` (RP.3.9, a cook's public profile and each of its three sections, anonymous and on the
  public-read limit, which the profile page renders from), `/api/v1/me/profile` (RP.3.9, the account's own profile,
  on the account limit), `/api/v1/me/reports` and `/api/v1/me/blocks` (RP.3.10, what this account has reported and
  the cooks it has blocked, both on the account limit; a report reopens the thing's own queue item and a block is
  applied to every public read where the reader is known) and
  `/api/v1/admin/community/audit` (RP.3.2, `PlatformAdmin`'s read of this service's admin audit log) → Community;
  `/api/v1/contributors` (RP.4.3, a contributor's public page — the page a byline links to — anonymous and on the
  public-read limit, and **Editorial's first public read of any kind**) and
  `/api/v1/articles` (RP.4.4, an article's public page, which the SSR host renders) and
  `/api/v1/sitemaps/articles` (RP.4.4, every published article, which the SSR host writes `/sitemaps/articles.xml`
  from) → Editorial, with `/api/v1/admin/cms` (RP.4.1, the editorial desk: the pieces the desk is working
  on and the moves through the workflow, and RP.4.2's `…/recipe-tests`, where the test kitchen records what it found
  about a recipe and finds that recipe by the address on its page, RP.4.3's `…/contributors`, where the desk
  writes the pages whose names go under a piece's title, and RP.4.4's `…/articles/{id}`, where one article's head and
  the blocks it is built from are written — every move through the workflow stays on `…/items`, because
  there is one state machine and one route to take a piece along it) and `/api/v1/admin/editorial/audit` (RP.3.1, `PlatformAdmin`'s read of this
  service's admin audit log), both on the account limit — Editorial's public reads are a contributor's page (RP.4.3),
  an article's (RP.4.4) and the articles' part of the sitemap (RP.4.4); `/api/v1/ads` (RP.4.7, the ad slots of a recipe or an article, anonymous and on the public-read
  limit), `/api/v1/affiliates` (RP.4.6, the affiliate links a recipe or an article shows, anonymous and on
  the public-read limit) and `/api/v1/admin/commerce` (RP.4.6, the desk's affiliate links, and `PlatformAdmin`'s read of
  this service's admin audit log, on the account limit) → Commerce; `/api/v1/households/{slug}/grocery` → Commerce;
  `/api/v1/households/**` (RP.5.8's `…/meal-plans/{weekStart}`, the week a household is planning, among them) and
  `/api/v1/me/household-invitations` (RP.5.1, an invitation from the side of the person who
  holds it, whose token is always in the body) → Household, both on the account limit; `/api/v1/me/billing` → Commerce; `/api/v1/me/notifications` → Notifications;
  `/api/v1/me/preferences`, `/api/v1/me/consent`, `/api/v1/me/data-exports`, `/api/v1/account/**` → Identity
  (`/api/v1/account/consent-policy`, which every visitor's banner reads, on the public-read limit);
  `/api/v1/media` → Media (RP.1.1: `/api/v1/media/uploads` on the account limit and with its own raised
  `MaxRequestBodyBytes`, the rest on the public-read limit, because a page fetches many renditions);
  `/api/v1/me/ai` → AI (RP.3.3, the account's own AI allowance — the service's only route, because AI work arrives on
  `ai-requests` and never as a request), with `/api/v1/ai/**` to come with the kitchen assistant (AI-01). RP.3.4 adds
  no browser route: the moderators' queue gains a `sort` on the route it already had, and the AI service reads one
  queued item at Community's `/internal/v1/moderation/items/{id}`, which is never routed from a browser; RP.3.6 adds
  the AI service's second such read, Recipes' `/internal/v1/recipes/assist/{id}`, which is never routed from a browser
  either; RP.4.2 adds **no browser route** of its own — the test kitchen's verdicts are under the `/api/v1/admin/cms`
  the desk already had — and Editorial's read of Recipes' `/internal/v1/recipes/test-kitchen/…`, which is never routed
  from a browser either;
  `/hubs/household/{householdSlug}` (SL-06, RP.5.7, the household's live lists) → Household, on the account limit. The
  upgrade is one request like any other: the gateway strips what a caller sent, reads the session on `/hubs` as it does
  on `/api`, and attaches a user token for Household. The hub carries no content — only which list changed and who
  changed it — so every page re-reads through the ordinary authorised reads. A route added to a service is added to this table in the same change.
  A route that belongs to a service names it in its `Metadata.Service`, which is the audience of the user token the
  gateway attaches; a route without one (the SSR and web hosts) is given no token and no session.
- The gateway reads the session, and checks the antiforgery token, on `/api`, `/hubs` and `/bff` and nowhere else.
  `GatewayRouteTableTests` fails a route that asks for a user token on a path the session is not read on, because such
  a route would reach its service with no token at all.
- **The session's own routes** (`/bff/…`) are the gateway's, not a service's: `GET /bff/antiforgery`,
  `GET /bff/session`, `POST /bff/sign-in` and `POST /bff/sign-out` (RP.0.5, PC-35). Every unsafe request to `/bff` or
  `/api` carries the antiforgery token in `X-XSRF-TOKEN`.
- **Internal routes** (`/internal/**`) are never routed from browsers. The gateway's own internal route, the service
  token endpoint `POST /internal/v1/tokens`, answers only on its internal endpoint, which the AppHost does not
  expose (PC-19).
- The gateway does no composition and holds no business logic. A page that needs several services calls them from
  the browser or the SSR host; a hot composite read that genuinely needs one round trip gets a decision record.
- **Webhooks** (`/api/v1/webhooks/{provider}`, routed to the service that owns the provider — Stripe and grocery
  partners to Commerce) take no session or antiforgery token, have their own size and rate
  limits, and are verified by the API before parsing.

## Edge policy

- YARP routes only the paths required by the browser.
- Strip client-supplied `Authorization`, forwarding and internal identity headers before adding trusted values.
- CORS names the configured SPA origin and allows credentials; never reflect arbitrary origins.
- Apply security headers, request-size limits, rate limits and correlation identifiers at the edge. Public search
  and anonymous reads have their own rate-limit policy.
- The document CSP carries a per-response nonce the gateway makes (`DocumentNonce`, RP.0.4): it replaces any
  `X-PantryCooks-Csp-Nonce` a caller sent, forwards its own to the SSR and web hosts, and names the same value in the
  policy. Scripts and style elements need the nonce; nothing inline runs without it. `style-src-attr` alone allows
  inline style attributes, which a server-rendered page carries from Angular's style bindings.
- The document CSP's `frame-src` is the one ad page's origin (`Ads:FrameUrl`, MN-01, RP.4.7) on a public page, and `'none'`
  under `/app/**` and wherever none is configured. An ad network is never named in `script-src`: its script runs in that
  frame (`.claude/rules/commerce.md`, "Ads").
- Public SSR responses may be cached at the edge **only** when the response is identical for every visitor; a
  response that varies by session is never cached at a shared layer. A page carrying a nonce is caching it with
  that nonce, so a cached public page needs the hash-based policy a caching prompt designs, not this one.
- Upload routes use explicit size/type policy and streaming; a raised limit is set on both the API action and the
  gateway route (`UploadRouteLimitDriftTests`).
- Development and production preserve the same browser security model even if hosting differs.
- OpenAPI is development-only unless a concrete operational need justifies protected production access.

The gateway is not a business layer. It authenticates the browser session, enforces edge policy and forwards.
