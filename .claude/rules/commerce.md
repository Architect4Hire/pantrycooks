# Commerce: Grocery Partners, Ads and Premium

Affiliate links, grocery, ads and premium live in the **Commerce** service, which RP.4.6 created for the first of them;
the rest of this file is true of each once its own prompt has built it. For grocery it keeps a membership projection from Household to
authorize household routes, and a read of each list it hands off comes from Household's internal API at hand-off time.

## Affiliate links

GR-09, RP.4.6, `rp-4-6-affiliate-links.md`.

- **The disclosure sits beside the links.** `pc-affiliate-links` (`src/app/shared/affiliate-links/`) is the only thing
  that draws one: the sentence above the links and "Affiliate link, <shop>" on each are its own template, and the page
  contract's `affiliate-link` rule fails any other (PC-396). A programme with wording of its own needs it added there.
- **Links carry no account data.** There is no column for any, the public reads take no caller and answer everybody alike,
  and the address goes out exactly as an editor wrote it, straight to the shop. The shop is told which site sent the
  visitor and never which page (`referrerpolicy="origin"`, PC-399). No click is counted.
- A link is for one of Catalog's equipment terms or ingredients, from Commerce's own copy of both, and a merge is followed
  when the link is read (PC-398). That copy holds no allergen or diet answer: a link never says a product is safe, free of
  anything or suited to a diet.
- A recipe shows at most six, after the recipe and before the reviews, one for each thing it uses: the newest that is on
  (PC-394). An article shows the ones its writer placed (PC-395). Never in cook mode, never beside an ingredient or a
  step, never on paper, and no price, because one goes stale.
- An `Editor` keeps them and the four desk roles read them; every change is audited; a link is turned off, never deleted
  (PC-397).

## Grocery partners

- Every partner sits behind the application-owned grocery gateway interface; no partner type leaves its adapter, and
  adding a partner changes no client code (`.claude/rules/external.md`).
- **Checkout always happens on the partner's site.** PantryCooks never takes payment for groceries and never holds a
  card for them.
- Only what one order needs leaves PantryCooks: products, quantities, store. Never diets, allergens, the household's
  members or its pantry.
- Product matches and preferred brands are remembered **per household and per store**.
- Prices and availability show their store and time and are never cached past the partner's terms. Totals and costs
  per serving are labeled as estimates.
- A connected grocery account's tokens are credentials: encrypted at rest, revocable, never returned.
- Referral and affiliate attribution carries no personal data; reports are aggregates.
- Delivered orders and smart-device imports become pantry **proposals** the user confirms.

## Ads

- Ad slots reserve their height (no layout shift), lazy-load and respect a per-page budget so pages still meet Core
  Web Vitals with ads on.
- No ads in cook mode, inside an ingredient list or a method, or on any `/app/**` page that shows household data.
- Ads receive no diet, allergen, account or household data; consent decides whether any identifier is sent.
- Premium is ad-free, checked on the server.

## Premium (Stripe)

- Plans and prices are configuration; Stripe price ids map to plan keys and are checked at startup.
- Checkout for a first subscription, the Customer Portal for management; webhooks are verified before parsing, stored
  by event id and processed idempotently through the outbox; the object is re-read from Stripe before state changes.
- Test mode only until the owner allows live mode in configuration.
- Entitlements (ad-free, premium collections, advanced planning, higher AI allowance, cooking school) are published
  as `EntitlementChanged`; Editorial (paywall), AI (allowance) and Household (advanced planning) keep a projection and
  check it on the server. The browser only renders them.
- The metered paywall counts views on the server; crawlers see premium pages as the rules for paywalled content
  allow.
- In-app purchase in the mobile apps follows each store's billing rules.
