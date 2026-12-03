# RP.0.6 One Account across the Pantry Family

The decision record PF-01 asks for: how one person could hold one account across PantryPress, CreatorPantry and
PantryCooks, what each product would need from the other two, and the stable id PantryCooks reserves now so a later
link needs no change to existing accounts. It extends [`baseline.md`](baseline.md) (PC-12, B-13) and
[`rp-0-5-identity.md`](rp-0-5-identity.md), and continues their numbering.

Date: 2026-12-03.

| ID | Decision | Status |
| --- | --- | --- |
| PC-39 | Link accounts with proof of both sign-ins now; a family OIDC provider when single sign-on is needed | Decided by the owner (record approved 2026-12-03) |
| PC-40 | Every PantryCooks account has a stable external account id | Decided by the owner |

The owner approved this record on 2026-12-03. Nothing in PC-39 is built yet: the link arrives with the first
feature that needs one (below). Until a later record chooses option B, `.claude/rules/auth.md` still forbids an OIDC
server, OAuth clients and refresh tokens, a product never reads another's user tables, and each product keeps its own
sign-in.

## What each product runs today

| | PantryCooks | PantryPress | CreatorPantry |
| --- | --- | --- | --- |
| Accounts | ASP.NET Core Identity in the Identity service; email and password; no external login (PC-31) | ASP.NET Core Identity; email and password | ASP.NET Core Identity, a module of its one API; email and password |
| MFA | None (PC-32) | Optional TOTP (ACCT-001), required for `PlatformAdmin` (its auth spec) | None found in its records or rules (PC-34 read it as email and password only) |
| Session | Gateway BFF, `__Host-pantrycooks-session`, a Redis ticket (PC-35) | Gateway BFF, `__Host-pp-session`, host-only (its ADR 0013, amended by 0019, which leaves the cookie rule standing) | Gateway BFF, a Redis ticket (its B-02) |
| Token inside | Gateway-signed ES256, one audience per service (B-13 extended) | The API rebuilds the caller from the gateway's session | Gateway-signed ES256 (its B-13) |
| Authorization server | None | None | None; B-13 says mobile or third-party clients would need a new decision |
| Position on sharing | PF-01: a record first, then single sign-on once approved | Rules it out: BIZ-010, the binding rule, allows "no other shared account" than a per-site publishing key; ADR 0015 lists "a shared account or SSO between products" among its rejected options; ADR 0001 has it depend on no other product | No position recorded |
| Product-to-product link today | — | Per-site publishing keys, scoped, hashed, revocable (ADR 0015), which CreatorPantry uses to publish into PantryPress | Holds a PantryPress publishing key per connected site |
| Domain | `pantrycooks.com` (proposed) | `pantrypress.app` | its own |

Two facts shape every option:

- **The three products live on different registrable domains**, and each session cookie is host-only. No cookie
  can be shared, so single sign-on is only possible by a redirect protocol — in practice OIDC — never by a shared
  session store.
- **PantryPress rules out shared accounts in its own records** (BIZ-010). Any option beyond the status quo needs the owner to
  change BIZ-010 and ADR 0015 in PantryPress's repository, under PantryPress's own process. This record cannot do it
  (`CLAUDE.md`, "Out of bounds").

## PC-39 Link accounts with proof of both sign-ins now; a family OIDC provider when single sign-on is needed

**Status: Decided by the owner.** Chosen to propose on 2026-12-03 and approved with this record the same day.

### Options

| Option | What it is | Cost | Risk |
| --- | --- | --- | --- |
| **A. Shared Identity** | One account store and sign-in service used by all three products | Highest. Every product's sign-in, session revalidation and account pages are rebuilt around it; existing accounts in three stores are merged, and two people with one address in different products must be told apart | One outage stops sign-in everywhere. It breaks PantryPress's ADR 0001 and BIZ-010 outright. Unless it also runs OIDC it does not even give single sign-on (different domains), so it is A's cost with B's work still to do. A product reading another's tables, which RP.0.6 forbids, is the easy way to build it |
| **B. Family OIDC provider** | A new "Pantry Accounts" authorization server — OpenIddict in its own deployable, or a hosted provider such as Microsoft Entra External ID. Each product becomes an OIDC client; its gateway runs the code flow with PKCE, keeps its own BFF session and its own local account, and links that account to the provider's `sub` | High. A new deployable with its own keys, consent and recovery; an OAuth client and redirect flow in three gateways; B-13 superseded in two repositories (PC-12 here, B-13 in CreatorPantry); existing accounts migrated in by verified address with the person's confirmation | Real single sign-on, and the authorization server the native apps (NF-01, v1) will want anyway. The provider becomes a shared point of failure for sign-in. Needs BIZ-010 and ADR 0015 changed in PantryPress. A hosted provider adds a vendor and its cost per active user |
| **C. Account linking with proof** | Each product keeps its own accounts and sign-in. A person who is signed in to two products links them by proving both: a single-use code issued by one product is redeemed by the other, product to product, with the person signed in on both sides | Low. One link API, one link page and one link table per product; a product-to-product key per pair, like PantryPress's publishing keys | No single sign-on: two passwords remain. A weak link flow would be an account-takeover path, so the flow is the whole risk (below). PantryPress must still agree, since BIZ-010 allows only a per-site key — though a per-person link fits its stated reason (no product depends on another) |
| **D. Stay separate** | No link; PF-02 and PF-03 attribute creators by the publishing key and a profile claimed by hand | None now | Attribution and the creator profile (PF-02, PF-03) rest on a manual claim; PF-01 is not met |

### Proposal

**C now, B later.** Link accounts with proof of both sign-ins when a feature first needs to know that a PantryCooks
account and a PantryPress or CreatorPantry account are one person — creator attribution and profiles in PF-02
(RP.10.25) and PF-03 (RP.10.26). Move to a family OIDC provider (B) when the owner wants one sign-in, or when the
native apps need an authorization server, whichever comes first; that is a new record that supersedes PC-12 and B-13
here and B-13 in CreatorPantry. C's links carry over to B: a linked pair is exactly the mapping B's account
migration would otherwise have to guess from email addresses.

C needs no OIDC server, no OAuth client and no refresh token, so it is buildable under B-13 once approved.

### How a link would work (a design to approve, not built)

The product that will **hold** the link (Y) starts it, and the code is bound to the browser that started it, so a
code minted by someone else can never be redeemed into another person's account (the linking form of login CSRF).

1. **Start at Y.** A person signed in to Y asks to link their X account. Y's server makes a verifier (256 random
   bits), keeps it in the person's Y session — never in the page or the URL — and the page navigates, client-side,
   to X's link page carrying only the verifier's SHA-256 challenge and Y's product name.
2. **Prove X.** X's link page requires the person to be signed in to X (signing in if needed) and shows, in words,
   which X account is about to be linked to which product. On confirmation X's page *posts* for a link code: 256
   random bits, single use, valid ten minutes, bound to the X account and to the challenge, stored only as a hash.
   X's page navigates back to Y client-side with the code in the URL **fragment** — never a query string and never a
   server redirect's `Location`, so no server response, gateway log or telemetry ever carries it (as PantryCooks'
   email links already do, PC-33).
3. **Confirm at Y.** Y's page never redeems on arrival. It shows the Y account and asks the person to confirm; only
   then does Y's server redeem.
4. **Redeem.** Y's server calls X's partner API — `POST /partner/v1/account-links/redemptions` — with the code and
   the verifier from its own session, authenticated by Y's product key for X (scoped to linking, hashed at rest,
   revocable, rate limited, never logged). X consumes the code atomically — one conditional update that succeeds
   only while it is unused, unexpired and its challenge matches the verifier — and answers with a redemption id and
   the id X gives Y for that account (below), and nothing else. A retry with the same code and verifier gets the same
   answer, so a timeout never double-links or reports a false failure.
5. **Record.** Each side writes a link record in its own store: its own account, the other product, the id the other
   product gave, and when, unique on (account, other product). Neither product reads the other's tables, and neither
   learns the other's internal account id, password, session or email.
6. **Audit and tell.** Both sides audit the link, and each emails its own account that a link was made, with a way to
   undo it.

Rules for every link:

- **A matching email address never makes a link.** Two accounts with the same address may at most be *offered* a
  link, and only after both products have confirmed that address; the person still proves both sign-ins. Addresses
  get reassigned and verification rules differ between products.
- **A link is not a sign-in.** It never opens a session in the other product, and nothing in it acts as the person
  there. Publishing into another product still uses that product's own key or API (PantryPress's ADR 0015).
- **Each partner gets its own id for the person.** X never hands its `ExternalAccountId` itself to a partner: it
  hands an id derived from it for that partner (for example HMAC-SHA256 of the external id and the partner's name,
  under a key X keeps), and records it in the link. PantryPress and CreatorPantry therefore cannot tell, between
  themselves, that their two links are one PantryCooks person. The derived id is stable, so the link survives
  without storage until the key rotates; the link record keeps it across a rotation.
- **What crosses is that id only.** Anything more — a creator's display name and profile URL for attribution
  (PF-02, PF-03) — is its own versioned contract, shown to the person when they link. Never diets, allergens,
  household members, pantry or preferences (`.claude/rules/tenancy.md`).
- **Either side can unlink**, and account deletion in either product removes its links. The other product is told
  through its partner API by a durable delivery record with retry (`.claude/rules/external.md`, "Secrets and
  webhooks").
- **One answer for every failed redemption.** An unknown, expired, spent or mismatched code, a wrong key and an
  account already linked all get the same problem code in the same time, so redemption says nothing about whether an
  account or a link exists (`.claude/rules/api-contract.md`, "Shapes"). Codes are rate limited per account and per
  product key.

### What each product needs from the other two

| Product | Needs, under C | Needs as well, under B |
| --- | --- | --- |
| **PantryCooks** (this repository) | Its external account id (PC-40, done); the link page, the partner API (issue and redeem codes, unlink), the link table and a product key per partner, built by the first of RP.10.25 or RP.10.26 that needs a link | An OIDC client in the gateway; PC-12 superseded; the link table holding the provider's `sub` |
| **PantryPress** | The owner's change to BIZ-010 and ADR 0015 to allow a per-person account link; a stable external account id of its own; the same link page, partner API and link table | An OIDC client in its gateway; ADR 0001 reconciled with a shared sign-in dependency |
| **CreatorPantry** | A stable external account id of its own; the same link page, partner API and link table. Its B-13 is unaffected | B-13 superseded by its own record; an OIDC client in its gateway |
| **All three** | One shared contract for the partner API and the link-code format, versioned like PF-04's shared schema | The provider itself: a new deployable or a hosted tenant, its keys, consent screens and account recovery, and the order in which products move to it |

Changes in PantryPress and CreatorPantry are out of bounds for this repository; each is a record and a prompt in that
product.

### Consequences

- PantryCooks builds C's link when a feature first needs one (RP.10.25 or RP.10.26), and only once PantryPress's
  owner has changed BIZ-010 for a link with PantryPress.
- `.claude/rules/auth.md` keeps its PF-01 restriction and now points here.
- A person with accounts in two products keeps two passwords until B.

## PC-40 Every PantryCooks account has a stable external account id

**Decided by the owner, 2026-12-03.** PF-01's MVP asks for "a stable external account id" so that a later link needs
no migration of existing accounts.

- **`identity.Accounts.ExternalAccountId`**, a `uniqueidentifier`, required, under a unique index
  (`ExternalAccountIdIndex`).
- **Random**: a version 4 Guid from `Guid.NewGuid()` at registration, and `NEWID()` for accounts that existed
  before (version 4 in every value checked). It is
  deliberately not the time-ordered `AccountId`, so it says nothing about when an account was made or which accounts
  were made near it.
- **Not the `AccountId`.** The `AccountId` is the key every PantryCooks service holds; another product never learns
  it, so no other product's data can be joined to a PantryCooks service's tables by it.
- **Never changes.** EF refuses to save a change to it (`PropertySaveBehavior.Throw`). Nothing writes it after
  registration.
- **Never reused.** It will be erased with its account once RP.0.8 builds deletion; 122 random bits make a later collision negligible, and the
  unique index refuses one among the accounts that exist.
- **Not exposed yet, and never directly.** No route, contract or event carries it: tests read every type the Api,
  Contracts and Domain assemblies export, and both reviewed snapshots. Under PC-39 a partner is given an id derived
  from it for that partner, never the column itself.
- **Under B**, the provider's `sub` goes in a link record, not on the account: `.claude/rules/external.md` keeps
  provider ids off core entities. The external id remains PantryCooks' own.

### The migration

`20261203112754_ExternalAccountId` adds the column as nullable, gives every existing account its own `NEWID()`, then
makes it `NOT NULL` and unique — so it holds on a database that already has accounts. The `UPDATE` runs through `EXEC`
so the generated SQL script also works as one batch, and the `NOT NULL` change is plain SQL because EF's `AlterColumn`
looks up default constraints in `sys`, which `SchemaOwnershipTests` refuses.

How it was checked, and what is repeatable:

- **Repeatable, in `ExternalAccountIdMigrationTests`**: the migrations match the model, and the SQL Server script
  for this migration adds the column nullable, backfills it, then makes it required and unique, in that order, with
  no empty Guid anywhere.
- **Once, by hand, not repeatable**: on a throwaway SQL Server 2025 container, `Initial` applied, three accounts
  inserted, then this migration through `dotnet ef database update` (the `MigrateAsync` path the MigrationService
  takes): each account got its own id, none equal to its `AccountId`, every one version 4, the column `NOT NULL` and
  the index unique. A second database took the generated script as one batch with the same result. A repeatable
  test needs a SQL Server fixture in Identity's tests, which do not have one (they run on SQLite); it is a known gap.

## Process

The owner chose C to propose, and decided PC-40, before anything was built. The column, its migration and the
`.claude/rules/auth.md` note were therefore made before the owner reviewed this record; the owner approved it, with
the integration review's changes, on 2026-12-03.
