# RP.4.7 — Display ads

*Requirement MN-01, with NF-02. Builds on RP.1.10 (RC-12, the recipe page) and RP.4.6, which created Commerce.*

Decisions taken while making room for display ads. The rules the prompt exists for are **no ads in cook mode or inside
ingredients or steps, no layout shift, no diet, allergen or account data to an ad, and Core Web Vitals met with ads on**.
They continue the numbering of [`rp-4-6-affiliate-links.md`](rp-4-6-affiliate-links.md). The owner was shown the
placements and the budget before implementation and chose on three questions.

Date: 2026-12-21.

| ID | Decision | Status |
| --- | --- | --- |
| PC-401 | Two slots on a recipe, both after the recipe itself; two is the most any page may carry | Decided by the owner |
| PC-402 | Recipes and articles carry ads; no other page does | Decided by the owner |
| PC-403 | An ad never uses an identifier, so there is no advertising consent to ask for | Decided by the owner |
| PC-404 | An ad is a sandboxed frame on a domain of its own, and is told its slot and its size | Decided |
| PC-405 | The space is in the server's page; the ad comes when its slot is nearly in view, one at a time | Decided |
| PC-406 | One address turns ads on, for Commerce and the gateway together; unset, there are no slots | Decided |

```text
Commerce   GET /api/v1/ads/slots?page=recipe|article     anonymous → { slots: [{ key, frameUrl }] }
           recipe: recipe-middle · recipe-end      article: article-end
Config     Ads:FrameUrl (AppHost → Commerce and the gateway)
Gateway    frame-src: that origin on public pages, 'none' under /app and wherever it is unset
Web        shared/ad-slot — the one component, and the loader that decides when
```

## PC-401 Two slots, both after the recipe

**The owner's decision.** One after "About this recipe", before "Where to buy"; one at the foot of the recipe's column.
The alternatives were one slot, and a third straight after the method, which pays best and puts an ad between a cook and
the allergen labels. The rail beside the recipe was not offered: it is 288px wide and the common ad is 300.

**The list is code, not configuration** (`AdSlots`). A place is a place in a page's template, and a budget a deployment
could raise would not be one. The page contract's `ad-slot` rule holds the other half: an ad goes straight into one of
two templates, at most twice, inside no card, sheet, list or rail.

## PC-402 Recipes and articles

**The owner's decision.** An article has one, after its last block and never between two. Search, hubs, home and profiles
have none. The signed-in app never will: it shows somebody's own data.

## PC-403 No identifiers, so nothing to ask

**The owner's decision**, which RP.0.8 left here. The alternative was an `advertising` purpose on the consent banner whose
"yes" let the network personalise.

**What it costs.** Ads pay less, and **a network that insists on cookies or on running in our own page cannot be used**.
Google's may be one; that is the first question to put to a candidate.

**What it does not hide.** The browser fetches the ad from the network, which therefore sees the reader's network address
and browser, as any server does. The privacy page does not say so yet, and must before ads are turned on.

## PC-404 A frame of its own

RP.0.4's policy lets only our own scripts run, and an ad network is a stranger's script. So it never runs in our page: the
slot frames one page, on a domain of its own, where the network's tag lives. `script-src` is unchanged, and `frame-src`
names one origin.

| Word on the frame | What it stops |
| --- | --- |
| `sandbox` without `allow-same-origin` | storage, script cookies, and any reach into our page |
| … without `allow-top-navigation` | taking the reader away unasked; an ad they press opens a new tab |
| `credentialless` | cookies on the frame's own requests |
| `referrerpolicy="no-referrer"` | knowing which page this is |
| `allow=""` | camera, location, payment and the rest |

`credentialless` is Chromium's. Firefox and Safari keep third-party cookies apart by site by default, so a network could
count a reader's visits to us there and could not follow them elsewhere. **The ad page must not be on a `pantrycooks.com`
subdomain**, where a cookie would be a first-party one.

The address carries the slot and the size. There is nowhere to put a recipe, a diet, an allergen or an account: the route
takes the kind of page and no caller, and a test holds it to that.

## PC-405 Space first, ad later

- **The height is in the stylesheet**, so it is in the server's page: 300×250, or 728×90 where the column is 728px wide.
  The box is `contain: strict`; an ad that grows is clipped, and one that never comes leaves its space.
- **An ad is fetched when its slot is within 200px of the window**, after the page has loaded, one at a time with five
  seconds each. A slot nobody scrolls to costs nothing.
- **An ad is never refreshed**, and moving from one recipe to another in the page keeps the one it has.
- Not on paper, and not without JavaScript, where nothing could fill the space.

## PC-406 Off until there is an address

No network is chosen, so `Ads:FrameUrl` is empty and every page is as it was. One value goes to both hosts, and one parser
reads it (`AdFrameAddress`), because slots answered by one and refused by the other would be holes in a page. A value that
cannot be used is no ads and a warning in Commerce's log, never a host that will not start.

Commerce, rather than the web build, says which slots there are, because an ad-free membership (ED-07) is Commerce's to
know. **It will need a decision this prompt does not take**: the server renders one page for everybody, so a member's page
has to lose its slots in the browser without moving.

## Review

`@design-review`, the prompt's own `UTILIZATION`. **Three findings were taken:**

- **An ad was cut off on a 320px phone**, whose column is 288px. A column narrower than 300px now has no slot and no space
  for one.
- **The contract rule could be walked around**: by an `@for`, by a plain `<section>` around the ad, and by a frame made
  from code. It now names the elements an ad may be inside, rather than the ones it may not.
- **The page waited up to three seconds to hear about its ads.** It waits one.

**Two were declined:**

- **Premium members see ads.** There are none yet (ED-07). PC-406 says what that prompt has to decide.
- **Count the frame's first `load` event.** A frame says it has loaded as it is put in the page, before it has an address,
  so counting that one would start the next ad at once.

## Verification

- Commerce **72** tests, Platform **272**, Identity 163; the web's **603** app specs and 624 library specs; the page
  contract with one new rule and no new exemption; a clean build of both bundles. Commerce's contract gains one route.
- **Against a hostile stand-in ad** on an origin of its own, in Chrome, through the built SSR host and the gateway's own
  policy: it tried to use storage, set a cookie, read the page, take the reader away and grow to 3000×2000. All were
  refused, it kept to its box, and what it was sent was a slot, a size, no referrer and no cookie.
- **Core Web Vitals**, the recipe page, three runs each, medians:

| | Ads off | Ads on |
| --- | --- | --- |
| Lighthouse mobile, performance score | 85 · 85 · 84 | 84 · 85 · 84 |
| … LCP / CLS / blocking time | 3.4 s / 0.060 / 141 ms | 3.5 s / 0.028 / 161 ms |
| … accessibility, SEO | 100, 100 | 100, 100 |
| Phone at a quarter speed, scrolled and tapped, both ads loaded: LCP | 0.72 s | 0.71 s |
| … CLS, and how much of it was an ad's | 0.028 | 0.028, none |
| … worst interaction | 48 ms | 48 ms |

Lighthouse does not scroll, so with ads on it asked for none: that is the lazy loading, and why the second measurement was
made. **Ads change no figure by more than two runs differ.**

**LCP does not meet 2.5 s in Lighthouse, with ads or without.** On its slow 4G the page's text waits for its stylesheet and
fonts. That was so before this prompt. The stand-in speaks HTTP/1.1 from one process, so it is a warning about the budget
and not a verdict; NF-02 needs measuring on a deployment.

## Known gaps

- **There is nothing to show yet**: no network, no ad page. Whoever chooses one writes that page, on its own domain.
- **The creative's weight is not limited.** A browser gives no way to refuse a frame its bytes; the budget is the count,
  the place and the moment. A network's own limits have to do the rest.
- **The privacy page says nothing about ads** (PC-403).
- **An ad cannot be removed by paying** until ED-07 (baseline, conflict 6).
- **Nothing counts an impression.** The network does; MN-03 and AD-08 report revenue.
