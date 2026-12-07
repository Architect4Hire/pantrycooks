# RP.1.10 Recipe Page Decisions

Decisions taken while building the public recipe page, rendered by the SSR host, with schema.org `Recipe` JSON-LD, a
canonical URL and Open Graph tags (RP.1.10, RC-12). They continue the numbering of
[`rp-1-9-diet-allergen-tags.md`](rp-1-9-diet-allergen-tags.md). The owner approved the component tree and the JSON-LD
before implementation, and chose on two questions: the seed recipes the Rich Results check runs on come from a
development seed script that publishes them through the gateway, pictures included (PC-163); and the JSON-LD carries
no `suitableForDiet` (PC-160).

Date: 2026-12-07.

| ID | Decision | Status |
| --- | --- | --- |
| PC-157 | The SSR host reads Recipes directly by service discovery, and hands its outcome to the browser itself | Decided |
| PC-158 | A retired slug is a 301, a recipe that is not public a 404, a Recipes that did not answer a 503 | Decided |
| PC-159 | The page draws only what the public read answers; every later part waits for its own prompt | Decided |
| PC-160 | No `suitableForDiet` in the structured data | Decided by the owner |
| PC-161 | The personal panels are signed-out prompts on the server, and never ask a signed-in cook to sign in | Decided |
| PC-162 | A ruled list's row may carry its own number | Decided |
| PC-163 | Three seed recipes, published through the gateway by a development script | Decided by the owner |

```text
AppHost   ssr.WithReference(recipes.Api)                    no credential, no WaitFor
SSR host  server.ts → PageRequestContext.recipesApiOrigin   services__recipes-api__http__0
Web       /recipes/:slug   recipePageResolver → RecipePage { ready | not-found | unavailable }
                           RESPONSE_INIT 200 · 301 (Location) · 404 · 503 (Retry-After: 120)
          RecipePageComponent   pc-page-head · dl[pcFacts] across · pc-kitchen-panel ×3 · pc-topic-card ×4–5
                                pc-sheet + ul/ol[pcRuledList] · pc-recipe-picture
          RecipeHead            <title> · description · canonical · og:* · twitter:card · robots noindex
                                <script id="pc-recipe-structured-data" type="application/ld+json" nonce>
Library   ol[pcRuledList] > li[value] shows its own number
Tools     tools/recipe-seed/seed.mjs, recipes.mjs           development only
```

Recipes itself is unchanged: its public read already answered everything the page draws.

## PC-157 The SSR host reads Recipes directly, and hands its outcome to the browser itself

The SSR host reads Recipes' anonymous public read (`GET /api/v1/recipes/{slug}`) at the address service discovery
gives it (`services__recipes-api__http__0`, set by the AppHost's reference). It does not go back through the gateway
(`.claude/rules/seo-ssr.md`, "Rendering"). It sends no token, because the route is `[AllowAnonymous]` and the host never
acts as anyone. It uses the plain-HTTP endpoint, because the call stays inside the application's network and Node does
not trust the development certificate. `server.ts` reads the address once and passes it with each request in
`PageRequestContext`, beside the CSP nonce, so no application code reads `process.env`. With no address, the page
renders as unavailable and calls nowhere else.

The read has a 3-second timeout (`SERVER_READ_TIMEOUT_MS`). The recipe is the page's one required read, so this is the
page's whole budget for it.

The AppHost gives the SSR host the reference and nothing else. It gets no credential, so it never holds a token. It does
not `WaitFor` Recipes either: a host whose dependency is down should start, and the page should say the recipe is
unavailable (`.claude/rules/services.md`, "Operation"). `ApplicationModelTests` pins all three.

The browser reads the same route through the gateway. The server hands its decoded outcome to the browser in
`TransferState`, keyed by slug, and the browser reads it once and removes it, so hydration never reads Recipes a second
time. Angular's HTTP transfer cache was not used, for two reasons. It keys by URL, and the server's absolute address and
the browser's relative path never meet under one key; `HTTP_TRANSFER_CACHE_ORIGIN_MAP` maps origins, but the browser's
request has none. It also caches successes only, so a not-found page would read again on hydration. Both requests opt
out of it (`transferCache: false`), so the recipe is not written into the page twice.

The recipe is read by a route resolver, not by the component. The server and the browser then both draw the page with
its data from the first render. A component that started empty would draw a loading state in the browser that the
server's HTML did not have, and hydration would not match.

## PC-158 301, 404, 503

The resolver sets the response's status in `RESPONSE_INIT`, which `@angular/ssr` 22 uses for the response it builds.
It also builds a redirect's response from that object, which was checked in its source.

- **A retired slug is a 301** to `/recipes/{canonical}` (RC-01, PC-99). Recipes answers the old slug with
  `redirectedFromSlug`; the resolver sets 301 and returns a `RedirectCommand`. The router then navigates to the
  canonical slug, which runs the resolver again. Left alone, that second run would set 200 over the 301 (seen in the
  first smoke run) and read Recipes a second time. So the resolver leaves the recipe it already has in `TransferState`
  under the canonical slug, and never overwrites a redirect status.
- **A recipe that is not public is a 404**, whatever the reason: a draft, hidden, retired, or never there. Recipes
  answers all of these alike, and so does the page: "We can't find that recipe". A 400 (a slug Recipes refuses
  outright) is read the same way.
- **A Recipes that did not answer is a 503 with `Retry-After: 120`.** That covers a timeout, a 5xx, no address, or an
  answer the decoder refuses. A crawler comes back later rather than dropping the page, and the visitor gets a
  notice and a "Try again" link.

Both error pages carry `noindex` and no canonical link or structured data. One `pc-page-head` serves all three states;
its heading says which (`DESIGN-SYSTEM.md`, "The two shapes").

## PC-159 The page draws only what the public read answers

The page follows `index.html`'s layout with what exists today:

- **The head:** the title as the one `h1`, the summary, a Tested badge, and the hero picture. It shows no diet badge:
  a bare "Gluten-free" at the top of the page reads as a guarantee, without the caveat the Diet and allergens card
  gives it (the review; PC-160's reasoning).
- **The facts:** prep, cook, rest, total, serves, makes, level.
- **The pantry panel**, then the ingredients beside the method.
- **Two more cards:** diet and allergens, and what the recipe is (taxonomy, source, published date, picture credit).
- **The gallery**, when there is one.
- **The rail:** this week's plan and the shopping list.

These parts wait for the prompt that builds them:

| Waiting for | Prompt |
| --- | --- |
| Timer buttons (a step shows its timer in words) | RP.2.4 |
| Ingredient check-off | RP.2.5 |
| Servings stepper | RP.2.1 |
| US/metric | RP.2.2 |
| Cook mode | RP.2.3 |
| Save | RP.1.19 |
| Plan, list and pantry panels | RP.5.8, RP.5.2, RP.6.5 |
| Reviews, ratings, made-its | RP.3.7, RP.3.8 |
| Bylines | RP.4.3 |
| Share | not scheduled |
| Ads | RP.4.7 |

A button that does nothing would be worse than no button.

- **Everything on the page is the server's.** That includes the step numbers, the total time, the headings to draw, the
  tag states and the batch's words. The page writes durations as words ("1 hr 15 min"), which
  `RecipeTimesServiceModel` names as the page's job, and adds, scales and converts nothing. The published date is
  formatted in UTC and `en-US`, so the server and the browser cannot disagree.
- **The diet and allergen card** lists every tag by state and opens with a fixed caveat: the tags are labels worked out
  from the ingredients, cross-contact is not checked, and "not confirmed" means the page cannot say either way. The
  words for an allergen's states are "Contains", "Not confirmed" and "Not in the listed ingredients". The page never says
  "free of", and a spec holds it to that.
- **Taxonomy terms are text, not links**, until hubs exist (RP.1.18). The breadcrumb is one link, home.
- **The structured data** is built by a pure function (`recipeStructuredData`):
  - the author's ingredient text, verbatim;
  - each step's text, the server's number as its position, and an anchor to the step;
  - `HowToSection`s for groups with headings;
  - times as `PT{n}M` in the server's minutes;
  - the hero's JPEG renditions as `image`, widest first;
  - `author` as PantryCooks for an editorial recipe only.

  There is no `aggregateRating`, `nutrition` or `video`, because no service answers them yet. The script is
  serialized with `<`, `>`, `&`, U+2028 and U+2029 escaped, so no recipe text can close it, and it carries the
  response's nonce, so the CSP needs nothing new.
- **The canonical URL is the request's own origin** plus `/recipes/{slug}`. `server.ts` already trusts only the
  gateway's forwarded host and scheme, and Angular checks the host against `SSR_ALLOWED_HOSTS`. Syndicated recipes'
  canonical URLs point at their source once PantryPress intake exists. There are none today.

## PC-160 No `suitableForDiet` in the structured data

The owner's decision. On the page, a diet label always sits beside its caveat. In a search result the caveat is gone,
and "gluten-free diet" reads as a claim the product does not make (`.claude/rules/recipes.md`: no health claim in any
label). The page still shows the labels. A later decision record may add the property for `suitable` diets.

## PC-161 The personal panels

The pantry, plan and list panels (`pc-kitchen-panel`) render one signed-out prompt on the server for everyone, because
the server never has the session (`.claude/rules/seo-ssr.md`). Each prompt has a sentence and a Sign in link to
`/app/account/sign-in`. In the browser, once the page has rendered, the panel asks the gateway who is signed in. A
signed-in cook gets a sentence saying the feature is not open yet, and no sign-in link. Until the check answers, the
panel shows the server's prompt, because hydration has to match the server's HTML, so a signed-in cook sees it for a
moment. Each Sign in link says what it is for to a screen reader ("Sign in to see your pantry"), so the page's three
links have three names. A check that cannot be answered
keeps the prompt, which is true of everyone. No pantry status, match, plan day or list line is drawn anywhere on the
page, and a spec holds that.

## PC-162 A ruled list's row may carry its own number

`ol[pcRuledList]` numbered its rows with a CSS counter that restarts in every list. A method split under headings is
one list per group, so a second group restarted at 1, while the server numbers steps 1 to n across every group (PC-117).
The library now shows an `<li value="7">` as 7 (`content: attr(value)`), and a row without one keeps the counter. HTML
gives `value` the same meaning, so a screen reader announces the same number. The page writes each step's server number
as its `value` and the first one as the list's `start`. The showcase shows a second group continuing the numbering.

## PC-163 Seed recipes, published through the gateway

RP.1.2 declined a starter recipe set (PC-102). RP.1.10 needs recipes to run the Rich Results test on, and Google treats a
recipe without an image as an error. The owner chose a development script over a migration or picture-less recipes.

`tools/recipe-seed/seed.mjs` does only what an editor does through the gateway:

1. Signs in.
2. Uploads one picture per recipe through Media: scanned, rendered, and announced to Recipes by event.
3. Creates each recipe as a draft, waiting out the picture and the taxonomy reaching Recipes.
4. Publishes it.

It needs an account that holds the Editor role. There is no route that grants a role yet, so the README gives the one
SQL statement the end-to-end journey uses. It refuses any gateway not on this machine, reads the password from the
environment, and can be run again: it skips what is published and publishes what an earlier run left as a draft.

The three recipes are written for PantryCooks: a traybake with named groups, a vegan stew, and cookies with a rest time
and a measured batch. Each picture is a plate of round shapes drawn by the script as a 1600×1200 PNG. There is no
photograph anyone holds rights in, and the alt text describes only what is drawn.

## Review

`@design-review` found no blockers. It raised six warnings and five suggestions. Changes made, with spec updates where they apply:

- The head's diet badges are gone (PC-159).
- "Not in the ingredients" is "Not in the listed ingredients".
- "Try again" is built from the slug, not the router's URL during a navigation.
- The browser's read has its own 10-second timeout, so a Recipes that never answers ends as unavailable rather than leaving the previous page on screen.
- The three Sign in links have distinct names.
- The not-found and unavailable notices carry no live role: they are on the page from the start, and the heading already says it.
- The rail is "Plan and shopping list".
- The ruled list's comment no longer claims what a screen reader says; nobody has checked one.

The rest are recorded below.

## Known gaps

- **A signed-in cook sees the sign-in prompt for a moment** before the session check answers (PC-161). Hiding it
  while checking would mean the server's HTML, and so a reader with JavaScript off, had no prompt either.
- **Sign in does not bring the cook back to the recipe.** The signed-in app's `returnUrl` is a path inside `/app/`,
  and a public page is outside it. Returning to a public page needs `safeReturnUrl` to learn a second base.
- **A syndicated recipe's canonical URL and credit.** The public read carries no source URL or attribution yet, so
  the canonical link is always PantryCooks' own. PantryPress and CreatorPantry intake (which has no prompt before
  it) adds both, and the head uses them then. No syndicated recipe exists today.
- **No loading bar on a public navigation.** `pc-loading-bar` belongs to a shell, and the public half has none.
  Today nothing navigates from one recipe to another inside the app.
- **The public body-size rule.** `DESIGN-SYSTEM.md`'s "one body size" is written for the landing page. The recipe
  page uses the library's smaller size for a step's timer and a caption. Whether the rule applies to a detail page
  is open.

- **The seed has not been run against a live stack, and the Rich Results test has not been run.** PantryCooks'
  AppHost was not running, and Google's tool takes a public URL or pasted code. The page's structured data was checked
  by specs and by rendering the SSR build against a stand-in Recipes. The owner runs the seed and pastes each page into
  the test (README).
- **No Lighthouse figures.** `.claude/rules/seo-ssr.md` asks a public page change for before and after figures; there
  was no page before. The hero is fetched with high priority and never lazily, and every picture has its width and
  height. The real figures need the seed and the gateway.
- **The hero is the page head's 4:3 media slot**, 11rem beside the title on a wide screen and full width on a phone.
  The mockup's large hero would need a library change to `pc-page-head`.
- **The signed-in half's shell is not on this page.** No public header, nav or footer exists yet; the page's only way
  out is the breadcrumb home.
- **A page Recipes did not answer is not retried in the browser**; "Try again" reloads it.
