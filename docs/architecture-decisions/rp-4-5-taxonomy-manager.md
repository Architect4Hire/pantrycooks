# RP.4.5 — Taxonomy and hub manager

*Requirement AD-04. Builds on RP.1.6 (RC-06, the managed taxonomy) and RP.1.18 (BR-02, the category hubs).*

Decisions taken while giving the taxonomy its editors: creating, renaming, retiring and merging terms, and writing the
landing copy of the hubs those terms have. The rule the prompt exists for is that **a merge rewrites references and
redirects the old hub's address, and a term in use is retired, never deleted**. They continue the numbering of
[`rp-4-4-articles-recipe-cards.md`](rp-4-4-articles-recipe-cards.md). The owner was shown the operations before
implementation and chose on two questions: where hub copy lives (PC-389) and the operations themselves (PC-391).

Date: 2026-12-21.

| ID | Decision | Status |
| --- | --- | --- |
| PC-389 | A category hub's landing copy is Catalog's, on the term; it replaces where PC-213 put it | Decided by the owner |
| PC-390 | The copy is plain text for three facets; left out of a save it is kept, and an empty list clears it | Decided |
| PC-391 | Five operations, the `Editor` role's; a key is an address for good, and there is no delete | Decided by the owner |
| PC-392 | Recipes moves the references itself, from what is left to do rather than from a queue | Decided |
| PC-393 | The old address answers with the survivor's hub, and a search's old filter with the survivor | Decided |

```text
Catalog  catalog.TaxonomyTerms + MergedIntoId   ·   catalog.TaxonomyTermLandings (TermId, Locale · Lede · Body)
         GET  /api/v1/admin/catalog/taxonomy?facet=&state=&q=&cursor=&limit=
         GET  …/{id}   ·   POST …   ·   PUT …/{id}   ·   POST …/{id}/retire | reinstate | merge       (Editor)
         Catalog.TaxonomyTermChanged.v1 + mergedIntoId? + landing?[{ locale, lede, paragraphs }]
         catalog.taxonomy-term.created | saved | merged | retired | reinstated                         (audit)
Recipes  recipes.TaxonomyTerms + MergedIntoId   ·   TaxonomyMergeSweep, every 30 s
Search   search.TaxonomyTerms + MergedIntoId, LandingLede, LandingParagraphs
         GET /api/v1/search/hubs/{kind}/{key} + redirectedFromKey?
Web      /app/admin/catalog/taxonomy — the library, a term in a drawer, a merge in another
         /cuisines/<merged> → 301 /cuisines/<survivor>
```

## PC-389 A category hub's landing copy is Catalog's, on the term

**The owner's decision.** RP.1.18 wrote 61 hubs' copy in Search's code and said Editorial would own it once Editorial
existed (PC-213), which is what `services.md` said too. This prompt names Catalog. The alternatives shown were
Editorial's workflow — a content kind, an event, a Search subscription and a second screen — and leaving the copy in
code.

Catalog won because the copy is a fact about the term: it is written on the screen that names the term, retired with it
and left behind by a merge, and it reaches Search on the event Search already reads. The 61 hubs' words moved as they
were into `StarterHubCopy`, loaded once per version by the starter loader, only into a term that has none. Search keeps
no words of its own but the composed floor (PC-214).

**What it costs.** The copy goes live on save with no second person's approval, unlike an article's.

**What it does not change.** A *seasonal* hub's copy is still Editorial's (`EditorialKinds.Hub`, ED-05, RP.10.19).

## PC-390 Plain text, for three facets, kept unless it is sent

- Only a cuisine, a main ingredient and an occasion have hubs, so only they take copy: `TaxonomyFacets.WithHubs` is
  published vocabulary, and a test holds Search's hubs to the same three.
- One sentence of at most 300 characters, and one to six paragraphs of at most 4,000 between them. An editor types one
  text with blank lines; where a paragraph ends is Catalog's rule, and the event carries the paragraphs.
- A page draws it as text and never as markup, so nothing written can become a link or a script.
- **A save that leaves `landing` out keeps it**, for PC-116's reason: prose lost to a client that did not know about it
  cannot be put back. An explicit empty list clears it. The page sends it only when it was changed.
- **What the words claim is the editor's to answer for.** No code can check that a hub does not call its recipes free of
  an allergen, healthy or kosher, so the form says it beside the field.

## PC-391 Five operations, a key that is for good, and no delete

**The owner approved** create, rename, retire/reinstate and merge, all the `Editor` role's as the ingredients' are
(PC-58), a merge included.

- **A rename changes the name and never the key** (PC-128 stands). A wrong address is put right by creating the right
  term and merging the wrong one into it, which moves the recipes and redirects the address.
- **A key is never used twice**, in any state: a retired term's hub may come back and a merged one's redirects, and
  neither may come to mean something else.
- **No delete at all.** The restriction forbids deleting a term in use, and Catalog cannot know whether one is without
  asking every service that might hold it.
- **Two offered terms of a facet may not share a name**, compared as `MatchingForm` compares words. It is checked and
  not constrained, so two editors writing the same name in the same instant would both succeed; a merge cures it.
- **A merge is within a facet, into an offered term, and permanent.** The survivor keeps its own words. Every earlier
  duplicate is pointed straight at the new survivor, so an address redirects once however many merges it has been
  through. The survivor's version moves too, which is what makes one of two crossing merges lose its race.
- Every change names the version it was read at, and writes the change, one audit row and each touched term's event in
  one save. A refusal writes none of them.

**The merge travels on the term's own event**, as an optional `mergedIntoId`, where PC-133 expected an event of its
own. An ingredient's merge already travels that way, and it means the startup backfill carries a merge the broker lost,
which a one-off event could not.

## PC-392 Recipes moves the references, from what is left to do

The event only changes the projection. `TaxonomyMergeSweep` then rewrites the recipes a hundred to a transaction, and
publishes the public ones again, so Search follows without working out a merge for itself.

**There is no queue.** `RecipeTagRefreshes` needed one because a changed answer leaves no trace in a recipe; a merge
does. The recipes that still name a merged term *are* the work, so events in any order, a pass that stops half-way and a
save that raced the merge all end the same way. A survivor that has not arrived yet is waited for.

- A recipe that named both terms has the survivor once, in the earlier place, with the rest closed up.
- Drafts, submissions and hidden recipes move too, and so do tag proposals nobody has answered (RP.3.6).
- A save that sends a merged key is written with the survivor. The recipe's own version is not moved, so a form that was
  open through the merge still saves.

**What it costs.** For up to half a minute after a merge a published recipe shows neither cuisine.

## PC-393 The old address, and the old filter

Search answers a merged key with the survivor's hub and `redirectedFromKey`, as Recipes answers a retired slug (PC-99),
and the hub's resolver turns that into a 301 — on the server a real one, with Search read once. The term is read on
every hub request rather than from the held figures (PC-212), so a merge, a rename, a retirement and new words all show
at once; the counts beside them still lag by up to five minutes.

`/search?cuisine=<merged>` is read as the survivor, and the answer says which value it used. A **retired** key is still
refused there and its hub is still a 404: nothing stands for it.

## Deploying it

The new fields are optional, so an older Recipes or Search ignores them — and, having kept the term at that version,
would never read them again. Both consumers' migrations therefore set every projected term's `Version` to 0, and the
backfill each runs when it starts reads the terms afresh.

## Review

`@api-contract-checker`, the prompt's own `UTILIZATION`, found nothing breaking and confirmed every contract change is
additive. **Three findings were taken**, the first two with a test:

- **An address could be a 404 between two merges' events**, which a crawler may take as final. Search now follows a
  merged term for a few steps, as Recipes did already, for a hub and for a search filter.
- **A term that says it is merged and names no survivor was kept**, never swept and never redirected. Recipes and Search
  both dead-letter it now, with the reason.
- **Two routes declared the wrong 409 shape** in the OpenAPI document.

**Declined, with the reason:**

- **The merged term's copy is dropped without warning** — it is warned about, in the merge drawer, before the button can
  be pressed.
- **No idempotency key on create or merge.** A retry cannot make a second term or a second merge; it is told the key is
  used or the term is merged. The ingredients' routes are the same.
- **A cycle would be swept for ever, and every replica sweeps.** Catalog cannot publish a cycle: a merged term is never
  changed again except to follow its survivor. Two replicas on one page cost a logged retry.
- **A merged term reads as retired to an editor** until the sweep reaches the recipe, which is half a minute.

**Three defects were found by looking at the running page**, which no spec had caught: a drawer's facts ran into the
form's first heading, its footer's buttons touched, and the facts pushed the form below the fold.

## Verification

- Catalog **346** tests, Recipes **934**, Search **202** (33 skipped without an engine), Platform 246, BuildingBlocks 217;
  the web's **554** app specs and 624 library specs, the page contract with no new exemption, and a clean build of the
  library, the signed-in bundle and SSR.
- **On a real SQL Server 2025**, in a throwaway container: the three migrations, the version reset, the list's cursor
  over all 112 terms, wildcards read as text, and the whole path — create, publish, merge, sweep, old hub — through the
  services' own facades. 15 checks. Two of them SQLite could not answer: the keyset order and the case-insensitive
  collation.
- **In a browser**, against a stand-in API: the library, the edit, create and merge drawers, light and dark, 1280px and
  390px, with nothing wider than the window and every target 44px. The built SSR host answered `/cuisines/sicilian` with
  one 301.

## Known gaps

- **`TaxonomyJourneyTests` compiles and has never run.** Docker was available, but the whole AppHost beside a
  developer's live one was more memory than the machine had free. The Service Bus emulator, the outbox dispatcher and
  the gateway between these services are therefore unproven for this change.
- **The manager does not say how many recipes a term has**, so an editor merges or retires without a count. Catalog does
  not know it.
- **The hub copy is written in one language**: the API takes every language the catalogue serves, and the page writes
  `en-US` and keeps the rest.
- **A merged term's old words are kept on its row and shown nowhere.**
- **Retiring asks no question first**, there being no `ConfirmService` yet; it is undone by reinstating.
- **No `[OperationLimit]`**, as every prompt since RP.0.8 has recorded.
- **No Lighthouse run**: the hub page's markup did not change.
