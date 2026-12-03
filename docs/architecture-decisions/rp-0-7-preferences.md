# RP.0.7 Account Preferences Decisions

Decisions taken while building the account's preferences in the Identity service (RP.0.7, AC-03, NF-09). They extend
[`rp-0-5-identity.md`](rp-0-5-identity.md) and [`rp-0-6-pantry-family-accounts.md`](rp-0-6-pantry-family-accounts.md),
and continue their numbering. Where the owner chose, the record says so.

Date: 2026-12-03.

| ID | Decision | Status |
| --- | --- | --- |
| PC-41 | Diets and allergens are stable keys in Identity now; Catalog adopts the same keys | Decided by the owner |
| PC-42 | The default store is Commerce's, not a preference | Decided by the owner |
| PC-43 | Dislikes are the person's own words for now | Decided by the owner |
| PC-44 | Diets and allergens are protected at rest by the database's encryption | Decided by the owner |
| PC-45 | The first account-owned entity, and how a context filters it | Decided |
| PC-46 | A save names the version it was read at | Decided |

## PC-41 Diets and allergens are stable keys in Identity now; Catalog adopts the same keys

Diets and allergens are Catalog's reference terms (`.claude/rules/services.md`), but Catalog is RP.0.9, after this
prompt. The owner chose fixed keys now rather than reordering the prompts:

- **Diets**: `vegetarian`, `vegan`, `pescatarian`, `gluten-free`, `dairy-free`, `low-carb`, `keto`, `paleo`.
- **Allergens**: the nine major food allergens of US law — `milk`, `eggs`, `fish`, `crustacean-shellfish`,
  `tree-nuts`, `peanuts`, `wheat`, `soybeans`, `sesame` — as NF-12 sets a US launch.
- **Skill levels**: `beginner`, `intermediate`, `advanced`. **Units**: `us` (the default) and `metric`.

They live in `Managers/Preferences/PreferenceChoices.cs` and are served with their labels at
`GET /api/v1/me/preferences/choices`, so the page names nothing itself. **RP.0.9 creates Catalog's diet and allergen
terms under these same keys**, and Identity then takes its list from Catalog's events; no stored preference is
migrated. Renaming a key is a breaking change; adding one is not. An empty allergen list means the person has told
us of none — never that they have none (`.claude/rules/recipes.md`, "Diet, allergens, nutrition").

## PC-42 The default store is Commerce's, not a preference

AC-03 lists "default store". A store is a grocery partner's, and a partner's ids are integration records in Commerce
(`.claude/rules/external.md`, `.claude/rules/commerce.md`), which is RP.9.x. The owner chose to leave it out of
Identity: the grocery prompt adds it in Commerce, beside the household's per-store product choices. AC-03 is otherwise
complete here.

## PC-43 Dislikes are the person's own words for now

Up to 30 short phrases (60 characters each), kept as typed, trimmed, each once ignoring case, with control and format
characters refused as display names refuse them. A later prompt links each one to a canonical ingredient once
Catalog's exist, keeping the person's words beside the link.

## PC-44 Diets and allergens are protected at rest by the database's encryption

NF-09 treats diets and allergens as sensitive. The owner chose the database's own encryption at rest (TDE, on by
default in Azure SQL) over encrypting the columns in the application, which would add key management and lose the data
with a lost key ring. What the application does:

- They travel only in request and response bodies — a `PUT`, never a query string or a path.
- They are never logged. The preferences code logs the account id and version only; EF's sensitive-data logging is
  off; a refusal names the field, never the value. `PreferencesApiTests.No_diet_allergen_or_dislike_ever_reaches_a_log`
  records every log line the host writes, at every level, through a save, a read, a refusal and a stale save, and
  fails on any of the values; it was checked by logging the dislikes on purpose.
- Nothing is published. `AccountPreferencesChanged` arrives with its first subscriber — Household, with the member's
  consent (`.claude/rules/tenancy.md`) — and nothing reaches an ad or analytics partner.

## PC-45 The first account-owned entity, and how a context filters it

`AccountPreferences` is the first account-owned row on the platform. It implements a new `IAccountOwned`
(`BuildingBlocks.Persistence`), is keyed by the account (one row each), cascades from the account row, and has a
global query filter on the caller's account.

- **The filter reads the caller.** `IdentityDbContext` has two constructors: options alone (the MigrationService and
  design time, which read no owned row) and options with `ICurrentCaller`, which dependency injection picks wherever a
  caller is registered — every API host and the test hosts. With no account on the caller, the filter matches
  nothing, so a context that somehow got the one-argument constructor reads no one's preferences rather than
  everyone's.
- **Writes are guarded as well as reads.** The filter guards queries; `IdentityDbContext` also refuses to save an
  added or changed `IAccountOwned` row whose account is not the caller's. A layer that passed the wrong id, or a host
  that registered no caller, fails there rather than writing outside the caller's scope. Deletes are left to erasure.
- **The account comes from the session only.** The facade takes the account from a user token; a service token, even
  one acting for an account, is not a person changing their own preferences, and is answered as not found (and
  refused 403 by the route's user-token policy before that).
- **Tests** use two accounts (`TwoAccountPreferencesTests`, and over HTTP in `PreferencesApiTests`): each reads and
  saves only its own, B's first save is not a stale write over A's, an `accountId` slipped into the body is ignored,
  the filter hides A's row from B and every row from a caller with no session, one context follows its caller from
  query to query, the write guard refuses another account's row and any row without a caller, a service acting for a
  real account is refused, and deleting the account deletes its preferences.

## PC-46 A save names the version it was read at

The record is replaced whole by `PUT`, and `.claude/rules/api-contract.md` asks for a concurrency check. The body
carries `version` — 0 for "nothing saved yet" — and a save from any other version is refused with
`account.preferences.stale.conflict` (409, retry `reread`), writing nothing. The version is an integer the
application bumps (a concurrency token), not SQL Server's `rowversion`, so the tests on SQLite exercise the same
check. A lost race between two first saves is caught by the key and answered the same way, but only once the
other save's row is seen; an account erased mid-save is answered not found, and any other failure is a fault, not a
conflict. The page then loads the
latest version and keeps what the person had chosen for them to save again.

Each of the three lists must be sent, even empty: a save that leaves one out is refused, so an allergen list is never
cleared by omission.

## Smaller decisions

- **The page** is `/app/account/preferences`, a settings page (DESIGN-SYSTEM.md): the head, one fixed place for what is
  true of the whole page, and one card with four form sections — Diets and Allergies as tiles, Dislikes as removable
  chips with an add field, Cooking with skill level, US / Metric and household size — under one Save. It sits in
  `AccountFrameComponent` beside the other account pages until there is a signed-in shell. The start page links to
  it.
- **Household size is a number field**, empty for "not told", rather than `pc-servings-stepper`, which always holds a
  number and would save one the person never chose.
- **The gateway** routes `/api/v1/me/preferences/**` to Identity (`identity-preferences`, the `account` rate limit),
  as `.claude/rules/gateway.md` already listed.

## Review

`@api-contract-checker` and `@household-isolation-auditor` read the change after it was built and found no blocker.
Applied: the write guard (PC-45), a narrower answer to a failed first save (PC-46), the household size checked as a
whole number on the page so a framework refusal never hides the field's message, decoders that require every field,
a gateway route assertion, and the tests listed under PC-45. Not applied: `[ActivatorUtilitiesConstructor]` on the
context's caller constructor, which the container's own constructor choice does not read; the write guard covers what
it was for. An `If-Match` header in place of the body's `version` was offered as more conventional and not required.

## Known gaps, accepted for now

- **The two concurrency races are tested through Business, not end to end.** A first save losing the insert race and
  an update losing the version token both happen inside one repository call, which the test host cannot interleave;
  `PreferencesSaveOutcomeTests` holds how Business answers each, and the stale check between calls is tested for
  real.

- **No in-app "discard changes?" question.** `ConfirmService` does not exist yet (RP.0.4's known gap), so the page
  warns on a reload or closed tab through `beforeunload`, and says "Unsaved changes" beside Save, but following a
  link inside the app leaves without asking. The page gains a `canDeactivate` guard with `ConfirmService`.
- **No consent to share with a household** yet: that is the household prompts' (MP-03), and needs this record's
  event.
- **No audit event** for a preference change; `auth.md` lists none for it, and the admin audit log is RP.3.1's.
