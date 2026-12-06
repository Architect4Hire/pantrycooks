# RP.1.7 Recipe Author, Source and Test-Kitchen Status Decisions

Decisions taken while giving a recipe its author, its source and its test-kitchen status (RP.1.7, RC-10). They
continue the numbering of [`rp-1-6-recipe-taxonomy.md`](rp-1-6-recipe-taxonomy.md). The owner approved the fields and
who may set each before implementation, and chose on the two questions the design could not settle: how "tested" is
set before Editorial exists, and what an author's account deletion does to the recipes they wrote.

Date: 2026-12-06.

| ID | Decision | Status |
| --- | --- | --- |
| PC-134 | The author is the account of the session that created the recipe, and nothing else | Decided |
| PC-135 | The source is the creating route's, from six names, and never changes | Decided |
| PC-136 | An imported or AI-adapted recipe is never public, refused at publication and filtered from every public read | Decided |
| PC-137 | An author's deletion keeps their recipes and clears the byline: `AccountErasure.Anonymize` | Decided by the owner |
| PC-138 | Until RP.4.2, the `TestKitchen` role alone marks an editorial recipe tested, on an interim route | Decided by the owner |
| PC-139 | What this prompt leaves to others | Decided |

```text
Recipes   + AuthorAccountId uniqueidentifier? (indexed) · Source nvarchar(40) NOT NULL DEFAULT 'editorial'
          + TestedAt datetimeoffset?

GET  /api/v1/recipes/{slug}                       + source · testKitchen { tested, testedAt }      (no author)
GET  /api/v1/admin/recipes/{id}                   + authorAccountId · source · testKitchen
PUT  /api/v1/admin/recipes/{id}/test-kitchen      { version, tested }       TestKitchen role only
```

| Field | Set by | Changed by |
| --- | --- | --- |
| Author | The server, from the session that creates the recipe | Never by a route; cleared by the author's deletion |
| Source | The server, by the route that creates the recipe | Never |
| Tested | The `TestKitchen` role, on an editorial recipe | The `TestKitchen` role (mark or unmark) |

## PC-134 The author is the account of the session that created the recipe, and nothing else

`CLAUDE.md` forbids taking an `AccountId` from a request body, so there is no author field on a create or a save.
`RecipeAdminFacade` reads the account from `ICurrentCaller` — the gateway token's subject — and passes it down as
`RecipeOrigin`; the repository writes it once, on the insert, and no save touches it. An editor who saves another
editor's recipe does not become its author.

`AuthorAccountId` is nullable: an existing recipe has no recorded author (the migration backfills none), and an
author's deletion clears it (PC-137). It is an **author key, not `IAccountOwned`**: a published recipe is every
visitor's to read, and a query filter on the caller's account would hide it from them (PC-88).

## PC-135 The source is the creating route's, from six names, and never changes

`.claude/rules/recipes.md` names six sources and the prompt four; all six are in `RecipeSources` from the first
migration, so the prompts that write `creatorpantry` and `ai-adapted` add behaviour, not vocabulary. Only the
editors' create exists, and it writes `editorial`. Community submission (CM-01), syndication (PF-02, PF-03), URL
import and AI adaptation each write theirs. A request cannot choose one, and nothing changes it afterwards. The
migration backfills `editorial`, because until now only the editors' route could create a recipe.

## PC-136 An imported or AI-adapted recipe is never public, and is no one's but its account's

RC-10's restriction is held in several places, because no route creates either kind yet and the prompt that does
must not inherit a way round it:

- both public reads (by slug and by the id a retired slug redirects to) return only `RecipeSources.Publishable`, so a
  row forced to `published` still answers a visitor 404;
- the editors' read and list leave it out too, so a private copy is 404 to an editor and a tester. It is one
  account's own, which no platform role may read (`.claude/rules/auth.md`), and a 404 does not tell staff it exists;
- the editors' publish publishes **editorial recipes only** and refuses everything else with
  `recipes.recipe.not_publishable.conflict`. A community or syndicated recipe becomes public through moderation
  (`.claude/rules/community.md`, PF-02, PF-03), never on an editor's say-so, and an imported or AI-adapted one never.

When URL import arrives, an imported recipe is account-owned (`.claude/rules/tenancy.md`): that prompt decides where
it lives and gives it its own filter and its erasure.

## PC-137 An author's deletion keeps their recipes and clears the byline

The owner chose to keep every recipe the account wrote, published or not, and clear its author, so it shows no
byline. A recipe's words are the recipe's; whose they were is the person's. Editorial recipes must not vanish when a
staff editor leaves.

`AccountErasure` gains **`Anonymize`**, which its own comment had held back for "a row worth keeping without its
person": the rows stay and the deletion rewrites them so they no longer name the account. `AccountDataCoverage`
treats it as account data — it must say what the export carries — and refuses it for an `IAccountOwned` table and for
a table with a personal column the rewrite would leave behind. `recipes.Recipes` is listed as `Anonymize`, not
exported, for PC-53's open question.

The account's **private copies** — imported or AI-adapted — are not anonymized but **deleted**, with everything
under them: they are account-owned (`.claude/rules/tenancy.md`), and a copy with no owner would be nobody's to read
and still hold the account's content. Their step references are deleted first, because that table's step side does
not cascade in the database (PC-118).

`EraseAccountAsync` stages the clearing with the tombstone sweep and saves it **in the same save as Recipes' answer**
to Identity, so Identity is told Recipes has finished only once no recipe names the account. Each recipe is touched
— its version and `UpdatedAt` move — so an editor holding the old version reads again. Its source and its test-kitchen
mark stay.

A session outlives its account by up to the gateway's revalidation interval, so a deleted account can still be the
caller for a few minutes, and its erasure will not run again. A create therefore checks the tombstone inside its own
transaction and writes such a recipe with **no author**.

Community drafts are an account's own until moderation publishes them; CM-01 decides what deletion does to them when
they exist.

## PC-138 Until RP.4.2, the `TestKitchen` role alone marks an editorial recipe tested

`.claude/rules/recipes.md` says Editorial's workflow decides `TestKitchen` status and Recipes stores it from
`RecipeTested`. Editorial does not exist until RP.4.1, so the owner chose an **interim route** in Recipes rather than a
field nothing can set:

- `PUT /api/v1/admin/recipes/{id}/test-kitchen { version, tested }`, `[Authorize(Roles = TestKitchen)]`;
- only an **editorial** recipe may be marked (ED-01 tests editorial recipes; decision 9: AI never passes for tested);
  anything else is `recipes.recipe.not_testable.unprocessable` — a source never changes, so it is not a conflict;
- marking what is marked, or unmarking what is not, changes nothing and answers before the version is checked, as a
  publish does, so a retry whose first answer was lost gets the recipe and the original date stays;
- a mark from an older version is `recipes.recipe.stale.conflict`.

The editors' controller now admits **either** role at the class and narrows each write: creating, saving and
publishing to `Editor`, the mark to `TestKitchen`. A tester has to read a recipe's version before marking it, so
reading is both roles'. An action added later without a role of its own is still staff-only. No role implies
another (`.claude/rules/auth.md`): an editor gets 403 on the mark, a tester 403 on every write, and a moderator or
platform admin 403 on both.

RP.4.2 replaces the route with Editorial's `RecipeTested` event, adds tester notes, and retires the route — an admin
route only PantryCooks' own screens call, so its removal is that prompt's decision with the snapshot diff in front
of it.

## PC-139 What this prompt leaves to others

- **No author on a public page.** A byline is a profile's (RP.4.3, CM-08), and an account id is not one. The editors'
  read carries the id.
- **No audit trail for the mark** until the admin audit log (RP.3.1, AD-09). `.claude/rules/recipes.md` says every
  transition is audited; none of Recipes' is yet.
- **No tester notes** — ED-01's, in RP.4.2.
- **No event carrying any of it.** Search's facets and Editorial's workflow get them on `RecipeVersionPublished` and
  `RecipeTested` when those exist.
- **No `[OperationLimit]`**, the gap every prompt since RP.0.8 has recorded.

## Review

`@test-gap-analyzer` found ten things. **Five were defects and are fixed**, each with a test that failed first:

- **The editors' publish went round moderation.** It published a community or syndicated recipe, and a test of mine
  asserted exactly that. The publish is now editorial-only, and the tests say a community or syndicated recipe is
  refused by an editor and public only once moderation has published it (PC-136).
- **Staff could read an account's private copy**, and the test kitchen's 422 confirmed one existed. The editors'
  read and list now leave both private sources out, so every staff route answers 404.
- **An author's deletion anonymized their private copies** instead of deleting them. They are deleted now, with
  their groups, lines, steps and step references (PC-137).
- **A session that outlived its account could still name it as an author**, after its erasure had run. The create
  now checks the tombstone in its own transaction.
- **A verdict left out of the body read as `false`**, taking the mark off and losing its date. `tested` is required;
  an omission is `recipes.recipe.invalid` under `tested`.

One test gap was closed beside them: an unmark from an older version is refused and the mark stays.

**Recorded rather than changed**, below: whether a content edit should clear the mark (the owner's question), the
migration's backfill run only against SQLite, no `CHECK` on `Source`, the race between a create that passed the
tombstone check and an erasure sweeping at that moment, the export's open question, and two name-only reflection
tests that the HTTP tests back with real values.

## Known gaps

- **Does a content edit clear the "Tested" mark?** Today a save keeps it, so a recipe marked tested at version 3 and
  then edited still says tested with the old date. Nothing in the rules decides it; RC-11's reviewed versions
  (RP.10.13) and ED-01's workflow (RP.4.2) are where it belongs, and **it is the owner's question**.
- **A create racing an erasure.** A create that passed the tombstone check a moment before the erasure's sweep, and
  committed after it, keeps the author. The window is the length of one request, the same kind RP.1.2's picture
  sweep closes with repeated passes; the author sweep makes one.
- **No `CHECK` constraint on `Source`**, the question about every table, and the migration's backfill has run only
  against SQLite, not SQL Server.

- **The recipe journey was extended but not run**: it needs Docker and `aspire run` stopped, and `aspire run` was
  live. It now reads the published recipe's source and test-kitchen mark and checks the public read carries no
  author while the editors' does.
