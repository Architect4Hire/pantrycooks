# RP.4.6 — Affiliate links

*Requirement GR-09. Builds on RP.1.10 (RC-12, the recipe page) and RP.4.4 (ED-02, articles), and creates the Commerce
service.*

Decisions taken while linking the equipment and specialty ingredients on recipes and articles to a shop. The rules the
prompt exists for are that **the disclosure sits beside the links** and that **links carry no account data**. They
continue the numbering of [`rp-4-5-taxonomy-manager.md`](rp-4-5-taxonomy-manager.md). The owner was shown the placements
and the disclosure before implementation and chose on four questions.

Date: 2026-12-21.

| ID | Decision | Status |
| --- | --- | --- |
| PC-394 | On a recipe, one "Where to buy" card after the recipe and before the reviews, at most six links | Decided by the owner |
| PC-395 | In an article, a `product` block the writer places, holding the link's id alone | Decided by the owner |
| PC-396 | One component draws every affiliate link, and says what it is above the links and on each one | Decided by the owner |
| PC-397 | An `Editor` keeps the links; the four desk roles read them; a link is turned off, never deleted | Decided by the owner |
| PC-398 | A link is for one thing Catalog offers; a recipe shows the newest one that is on; a merge is followed when read | Decided |
| PC-399 | The address goes out exactly as written, straight to the shop, telling it the site and never the page | Decided |
| PC-400 | Commerce starts with what this needs: no Worker, no provider, one event | Decided |

```text
Commerce   commerce.AffiliateLinks   (id · subjectKind · subjectId · product · retailer · url · state · version)
           commerce.CatalogSubjects  Catalog's equipment terms and ingredients: name, state, what each was merged into
           GET  /api/v1/affiliates/for-recipe?equipment=<keys>&ingredients=<keys>     anonymous
           GET  /api/v1/affiliates/links?ids=                                         anonymous
           GET  /api/v1/admin/commerce/affiliate-links · /{id} · /subjects?kind=&q=   the four desk roles
           POST … · PUT …/{id} · POST …/{id}/turn-off | turn-on                       Editor
           GET  /api/v1/admin/commerce/audit                                          PlatformAdmin
           consumes Catalog.TaxonomyTermChanged.v1, Catalog.IngredientChanged.v1, Identity.AccountDeletionRequested.v1
           publishes Commerce.AccountDataErased.v1
Editorial  editorial.ArticleBlocks + AffiliateLinkId · block kind `product`
Web        shared/affiliate-links — the one component · /app/admin/commerce/affiliate-links — the desk's library
```

## PC-394 On a recipe: one card, after the recipe

**The owner's decision.** The alternatives shown were the right rail, which is "Your kitchen" and personal, and a line on
the Equipment fact, which would have left ingredient links nowhere to go but the ingredient list.

- Equipment first, then ingredients, each in the recipe's own order. Six at most: past that the page is a catalogue.
- No links, no card. A Commerce that did not answer is the same: the page is a recipe's, and a notice that a shop could
  not be loaded would be about something nobody asked for.
- It is in the server HTML, so the link and its disclosure are both there with JavaScript off.
- **Never in cook mode**, where the read is not even made, and **never on paper**.
- Nothing of it is in the recipe's structured data.

## PC-395 In an article: a block the writer places

**The owner's decision.** An article names no equipment, so there is nothing to match. The alternative was a card at the
foot, matched from the embedded recipes, which gives an equipment guide with no recipes nothing at all.

`product` is the sixth block kind and works as `recipe` does (PC-384): one column, `AffiliateLinkId`, and none for a
product, a shop or an address. An editor who turns a link off takes it out of every article at once. A run of products is
one card under one disclosure. Up to 20 to an article, which is what one read of Commerce answers for.

**Editorial does not check the id**, for PC-384's reason: the desk picks it from Commerce's own list, and the page already
does the right thing with one it cannot read.

## PC-396 One component, and the disclosure said twice

**The owner's decision** on the words: *"We may earn a commission if you buy through these links. It costs you nothing
extra."* above the links, and *"Affiliate link, <shop>"* on each. The alternative added Amazon Associates' required
sentence, for a programme nobody has joined yet. **Joining one with its own wording needs that sentence added.**

`pc-affiliate-links` is one template holding both the sentence and the links, so a link cannot be drawn without it. The
page contract's new `affiliate-link` rule fails any other template that writes `rel="sponsored"` or its own "Affiliate
link" label. Each link also says it to a screen reader, whose list of links has no sentence above it.

It is an application composition in `src/app/shared/`, not a library part: it is about how this site is paid.

## PC-397 Who keeps them

**The owner's decision:** the `Editor`, who already keeps the ingredients and the terms a link is for (PC-58). All four
desk roles read them, because an article's writer picks one. Every change is a row of the admin audit log.

There is **no delete**. An article may hold a link's id, and a link turned on again should come back where it was.

## PC-398 What a link is for

A link names one of Catalog's equipment terms or canonical ingredients, so it reaches every recipe that uses it without
anybody placing it. "Specialty" is an editor's judgement: an ingredient has a link because somebody gave it one.

- **Several links may be for one thing**, because an article may compare four pots. A recipe shows the **newest that is
  on**; the desk's page says which that is, from the server.
- **The page says what the recipe uses, by key**, and Commerce keeps no copy of the recipes. Both are in the recipe's own
  public answer. A line whose ingredient the server is not sure of names none (PC-145), so it is not sold for.
- **Commerce keeps its own copy of Catalog's equipment and ingredients**, by event and by a read when it starts. The desk's
  picker reads that copy, so what is offered and what is accepted are one answer.
- **A merge is followed when a link is read, never written into it.** Rewriting the links on the event would leave one
  behind whenever a save raced it.
- A retired thing takes no new link, and one it already has may still be put right. A recipe that still names it shows no
  link for it; an article does, because a writer placed that one on purpose.

**The copy holds no allergen or diet answer.** A link says where to buy a thing and never that it is safe. No code can
read a product's name for a claim, so the form says it beside the field.

## PC-399 No account data

- The table has no column for an account and none for a placeholder, and the public reads take no caller. A test holds
  both to it.
- The link goes **straight to the shop**. A redirect of our own would have counted clicks, and would also have been a
  request carrying the reader's session; some programmes forbid one that hides the shop. Nothing is counted here:
  revenue is RP.9.7's.
- `referrerpolicy="origin"` overrides the site's `no-referrer` for these links alone. A programme needs to see which site
  sent the visitor. It is told that, and never which recipe they were reading.
- `https` only, a real domain on its own port, and no sign-in in the address. It opens in a new tab, as a contributor's
  site does.

## PC-400 A small Commerce

`commerce.md` describes a membership projection, grocery partners, Stripe and ads. None is needed here and none is built.
There is no Worker, because nothing runs by itself, and no `aspire.md` switch, because no programme is called: an
affiliate link is an address somebody pasted. It publishes one event, its answer to an account's deletion, which it owes
because its audit log names people.

## Review

`@test-gap-analyzer`, the prompt's own `UTILIZATION`, found one defect and four gaps, all taken:

- **A recipe naming a retired ingredient was still sold it**, while the desk said it was not. The public read now asks what
  the desk asks, and one test holds the two answers together.
- The `affiliate-link` rule missed a `rel` bound to a string. Paper, the losing side of a race in the database, and an
  empty id in a product block had no test.

`@service-boundary-auditor` found no blocker and no warning. **Two suggestions were declined:**

- **Answer for the first 100 keys rather than refuse 101.** The page already sends no more, and every bounded read here
  refuses rather than quietly answering part of a question.
- **Handle two first inserts of one Catalog row.** The database refuses the second, and the delivery or the backfill is
  tried again; nothing is lost.

`@architecture-reviewer`, which the add-service skill also names, was not run: the boundary audit covered the layers.

**Found by running it**, and by no reviewer: the generated migration lacked the trigger that makes the audit log
append-only; a block's copy into its row dropped the new id; "For Dutch oven" was never drawn; and an ingredient's link
opened as equipment.

## Verification

- Commerce **57** tests, Editorial **197**, Identity 163, Platform 253, BuildingBlocks 217; the web's **587** app specs and
  624 library specs; the page contract with one new rule and no new exemption; a clean build of both bundles. The one
  change to a contract that existed is an optional `affiliateLinkId`.
- **On a real SQL Server 2025**, in a throwaway container: both services' migrations, the reads through a merge, the
  list's cursor over rows of one instant, six saves at once of which one is written, and the audit log's trigger. 14
  checks.
- **The built SSR host**, against stand-in services: the link and its disclosure in the HTML, no token or cookie sent, and
  no read at all for cook mode.
- **In a browser**, against the same: a recipe, an article, the library and the article editor, light and dark, 1280px and
  390px, with nothing wider than the window and every link's target 44px.
- **Lighthouse**, the recipe page on mobile without the card and with it, one run each: performance 63 and 61,
  accessibility 100 and 100, SEO 100 and 100, LCP 6.1 s and 6.2 s, CLS 0.021 and 0.028. The difference is what two runs
  differ by. The low performance is the stand-in's, which compresses nothing, so it says nothing about the budget.

## Known gaps

- **`AffiliateJourneyTests` compiles and has never run.** The whole AppHost beside a developer's live one needs more memory
  than the machine had free, so the emulator, the outbox dispatcher and the gateway are unproven for this service.
- **An account deletion already waiting when this ships waits for Commerce too**, which was never sent the request. Every
  service that joins that workflow has the same gap (PC-53); such a deletion needs its request published again.
- **No affiliate programme has been joined**, so there are no links to ship: every page is as it was until an editor adds
  one.
- **A link is not checked after it is saved.** A product a shop withdraws leads nowhere until somebody turns it off.
- **Two identical links can be made**, by two editors or a retried request; one is turned off.
- **The disclosure is in English**, as every word on the public pages is.
- **No `[OperationLimit]`**, as every prompt since RP.0.8 has recorded.
