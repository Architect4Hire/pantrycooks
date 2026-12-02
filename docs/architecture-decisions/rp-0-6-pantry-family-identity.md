# RP.0.6 One Account Across the Pantry Family

The decision record PF-01 asks for: how one account works across **PantryPress**, **CreatorPantry** and
**PantryCooks**, what each product needs from the other two, and what PantryCooks reserves now so a later link needs
no migration. It extends [`baseline.md`](baseline.md) (PC-12, B-13) and
[`rp-0-5-identity.md`](rp-0-5-identity.md) (PC-31 to PC-38), and continues their numbering.

Date: 2026-12-02.

| ID | Decision | Status |
| --- | --- | --- |
| PC-39 | Accounts are linked by verified email; each product keeps its own credentials | Decided by the owner |
| PC-40 | The reserved family subject is the account's own `AccountId` | Decided by the owner |
| PC-41 | What the reservation guarantees, and the index that now holds it | Decided |
| PC-42 | What is **not** built, and what B-13 still forbids | Decided |

## What the three products actually run

Read on 2026-12-02 from `/Users/buddybear/Documents/source/pantrypress` and
`/Users/buddybear/Documents/source/creatorpantry`. This table is the evidence the decision rests on, and it corrects
PC-34, which recorded the conclusion ("nothing to reuse") without these details.

| | PantryCooks | PantryPress | CreatorPantry |
| --- | --- | --- | --- |
| Store | ASP.NET Core Identity, own service, `identity` schema | ASP.NET Core Identity, one module of one domain, `dbo.AspNetUsers` | ASP.NET Core Identity, one module of one API, `dbo.AspNetUsers` |
| Account key | `Guid` (v7) | `Guid`, wrapped as `AccountId` | **`string`**, `nvarchar(450)`, a `Guid.NewGuid().ToString()` |
| Cross-product id | none | none | none |
| Sign-in | email + password | email + password | email + password |
| External logins | none (PC-31) | none; `AspNetUserLogins` exists unused | none; `AspNetUserLogins` exists unused |
| MFA | **none** (PC-32) | **TOTP, optional; required for `PlatformAdmin`** | none |
| Confirmed address required to sign in | **yes** | **no** — confirmation gates publishing instead | yes |
| Address uniqueness in the database | on `NormalizedUserName` (PC-41 adds the address) | on `NormalizedEmail`, unique and filtered | on `NormalizedUserName` only |
| Change-of-address flow | none | none | none |
| Session | gateway cookie, Redis ticket, ES256 token per service | gateway cookie, **no ticket store**, shared-secret headers | gateway cookie, Redis ticket, ES256 token, audience `creatorpantry-api` |
| OIDC / OAuth server | none, forbidden by B-13 | none; no such package in the repository | none, rejected in its own B-13 |

Four findings shaped the decision:

1. **PantryPress may not depend on a sibling at runtime.** Its ADR 0001 decides that "PantryPress takes no package,
   project reference, or runtime call from CreatorPantry", and BIZ-010 that "PantryPress works fully without
   CreatorPantry. A CreatorPantry user can connect the two with a per-site publishing key and no other shared
   account." An authority *hosted by a product* would make PantryPress unable to sign anyone in alone — the thing
   ADR 0001 exists to prevent.
2. **No shared cookie is available to anyone.** PantryPress forbids any cookie scoped to `.pantrypress.app`, because
   tenant blogs run third-party advertising script on sibling subdomains. A family sign-in could only ever be a
   redirect or token flow, never a cookie handed across hosts. All three products use `__Host-` prefixed, host-only
   cookies.
3. **An address proves less than it looks.** PantryPress lets an account sign in before its address is confirmed,
   and its sign-up — like PantryCooks' — deliberately answers the same for an address that already has an account.
   So "an account exists on this address" says nothing about who reads the mailbox. `EmailConfirmed` is necessary
   but **not sufficient**: it proves someone with access to the mailbox clicked a link for *that account*, not that
   the account's password holder owns the mailbox. PC-39's "known gap" below sets out the squatting path that makes
   the difference, and the linking record must close it.
4. **Nothing cross-product exists to build on.** PantryPress has **no reference to PantryCooks at all** and no
   outbound syndication concept; `Post.AuthorAccountId` is nullable precisely because a post from outside has no
   author. CreatorPantry has no reference to PantryCooks either, and a recipe's actor fields are *workspace
   membership* `Guid`s, meaningless outside its database; its only byline is free text (`Recipe.AttributionText`).
   PF-02 and PF-03 are additive work in those products, not a hand-off waiting to be wired up.

## What each product needs from the other two

| Product | From PantryPress | From CreatorPantry | From PantryCooks |
| --- | --- | --- | --- |
| **PantryCooks** | the person behind a syndicated recipe, so attribution and PF-05's creator analytics resolve to one profile (PF-02) | the creator behind a published recipe, same reason (PF-03) | — |
| **PantryPress** | — | nothing: a per-site publishing key, by BIZ-010 | nothing today. PF-02 needs an outbound author identity it does not have |
| **CreatorPantry** | nothing | — | a destination and a way to name the creator a published recipe is by (PF-03); a channel for PF-06's community signals |

The asymmetry is the point: **PantryCooks is the only product that needs a cross-product identity at all**, and it
needs it for attribution, not for sign-in. Neither sibling needs anything from PantryCooks today. That is what makes
single sign-on the wrong thing to buy first.

## PC-39 Accounts are linked by verified email; each product keeps its own credentials

The owner chose linking. Each product keeps its own Identity store, its own credentials and its own sign-in. A link
between two accounts is an explicit act with these rules:

- **The user makes it, never the system.** A matching address is never enough on its own; nothing is linked by
  inference, by a background job or by an import.
- **Both sides must be proven.** `EmailConfirmed` is required on both accounts at the moment of linking. Finding 3
  is why: an unconfirmed row proves nothing about who owns the mailbox. A confirmation flag is necessary and not
  sufficient — see the squatting gap below, which the linking record must close before it treats a confirmed account
  as its address owner's.
- **Both sides must be held.** The person is signed in to both products, and a confirmation goes to the address on
  each side, so neither account can be attached to without its owner seeing it.
- **It is revocable and audited.** Either side may unlink; both the link and the unlink are audit events.
- **Only the subject crosses.** A link record carries the other product's name and subject and nothing else — no
  credential, no security stamp, no diet or allergen, no household.
- **No product reads another's tables.** A link is recorded by each product in its own schema, as an integration
  record (`.claude/rules/external.md`), never as a foreign key into a sibling.

**Options considered.**

| Option | Cost | Risk |
| --- | --- | --- |
| **One shared Identity store** | Reverses schema-per-service, and PantryPress ADR 0016, which already rejected sharing data stores; three repositories deploy in lockstep on any change to the user table. | One credential leak reaches all three products; one product's migration can lock the other two out. **Rejected.** |
| **An OIDC authorization server** | The largest build: a new deployable, a client registry, key rotation, logout propagation, discovery, and migrating or federating three live credential stores. Reverses PC-12 and B-13 here, and needs a new PantryPress ADR superseding ADR 0015's identity stance. | Becomes every product's sign-in single point of failure. Hosted by a product, it breaches PantryPress ADR 0001; standing alone, it is a fourth thing for one developer to run and secure. **Deferred**, see below. |
| **Link by verified email** (chosen) | Lowest: no new host, nothing in B-13 reversed, every product still ships and runs alone. | **It is not single sign-on.** The person still signs in three times. An address change breaks a link, and no product has a change-of-address flow. |

**The shortfall, stated plainly.** PF-01 is worded "One account across PantryPress, CreatorPantry and PantryCooks".
This delivers one *identity* — the three accounts are known to be the same person, which is what PF-02, PF-03, PF-05
and PF-06 actually need — and **not** one *sign-in*. An OIDC authorization server remains the only route to true
single sign-on, and it is deferred to its own decision record, to be written when a second product needs it rather
than now. Linking is reversible into it: the reserved subject (PC-40) is the `sub` such a server would issue.
A shared store is reversible into nothing.

**Consequences:** the MFA asymmetry is left where it lies. PantryPress requires TOTP of its operators and PantryCooks
has none (PC-32); because credentials stay local, neither product inherits the other's weaker factor, which an OIDC
authority would have forced a ruling on. A change-of-address flow becomes a prerequisite for durable links, and no
product has one — the record that designs linking must add it, and must keep `UserName` and `Email` in step
(PC-41).

## PC-40 The reserved family subject is the account's own `AccountId`

PF-01 asks for "a stable external account id" reserved now so a later link needs no migration. The owner chose to
reserve the account's **existing** `AccountId` rather than add a second column. So there is no new identifier and no
new column: `identity.Accounts.Id` is the subject, and
`PantryCooks.Identity.Contracts.PantryFamilyAccount` fixes the form it takes when it leaves the product —
`Subject` writes the plain hyphenated lower-case form, which is what CreatorPantry already stores and what
PantryPress's `Guid` converts to, and `TryParseSubject` accepts that spelling and no other, so two products cannot
agree on an account while disagreeing on its id.

**The cost, which the owner accepted.** A second column was recommended and not chosen; these are the consequences
the choice carries:

- **The internal key becomes an external subject.** `AccountId` is already in every service's rows, the gateway's
  session ticket (`NameIdentifier`) and the `sub` of every user token it mints. The same value is now *also* what
  would identify the person outside the product, so a leak of one product's logs or tokens is a leak of an
  identifier the others can be joined on. PC-42 says exactly where it does and does not appear today.
- **It leaks the account's creation time.** `AccountId` is a version-7 `Guid`, whose first 48 bits are the
  millisecond it was made (`Guid.CreateVersion7`). A subject therefore tells its holder when the person signed up.
- **It can never be re-keyed.** Once a sibling holds it, PantryCooks cannot change an account's id without breaking
  the link; a second column could have been rotated on its own.
- **A compiler cannot tell the two apart.** Where the two were different types, passing the wrong one would not
  build. Here, every `Guid` is a candidate, so the guard is `PantryFamilyAccount` being the only way to write one
  and a review noticing when something else does.

**If that is later judged too costly**, the way out is a second column added by the record that designs linking,
before any subject has left the product — which is why PC-42 keeps it unexposed.

## PC-41 What the reservation guarantees, and the index that now holds it

A reserved id is only worth the invariants behind it. Three are now stated on `Account`. They are **not equally
 enforced**, and the difference matters to whoever writes the linking record:

- **Assigned once, server-side**, at registration (`Guid.CreateVersion7` in `AccountBusiness`), and never accepted
  from a request. *Enforced by shape*: no ViewModel carries an id, that call is the only place one is made, and the
  key is `ValueGeneratedNever`. No test asserts it directly.
- **It never moves**: confirming an address, resetting a password and changing a password all leave it alone.
  *Held by a test* (`FamilySubjectInvariantTests`).
- **It is never reissued.** An erased account's id is not given to another person — RP.0.8 must keep the row or a
  tombstone for that reason, and this record is where that constraint comes from. *Documented only*: there is no
  erasure path yet, so there is nothing to enforce it against and no test.

Nothing in the service accepts an account id from a request today: a facade reads it from the gateway token, and the
internal session routes accept only the gateway's own service identity.

**One migration, and why it is in scope.** PC-39 joins accounts on a *confirmed address*, so "one address, one
account" is the invariant the whole scheme rests on. It was not enforced on the address. ASP.NET Core Identity's
`EmailIndex` is not unique, and its unique-email check runs only in `UserManager`; uniqueness held in PantryCooks
only because the user name is the email and `UserNameIndex` is unique. A change-of-address flow — which PC-39 says
linking will need — that set `Email` without `UserName` would have broken it silently, and the later record would
have needed a migration PF-01 asked us to avoid. `EmailIndex` is therefore now unique, filtered on
`[NormalizedEmail] IS NOT NULL` (`20261202163733_ReserveFamilySubject`), which adds no restriction that was not
already true in practice.

CreatorPantry has the same defect, on the same column, for the same reason, and **does not** have the index; the
record that designs linking should add it there in the same change. PantryPress already has it.

## PC-42 What is not built, and what B-13 still forbids

This record decides the shape and reserves the id. It builds **no link**: no link table, no cross-product route,
no sibling client, and no subject sent to or accepted from another product.

Where the id already appears must be said precisely, because the reservation does not change it and an earlier draft
of this record got it wrong. `AccountId` **is** carried inside the platform today, by RP.0.5's design:

- the gateway's session ticket holds it as `NameIdentifier` (`Gateway/Sessions/SessionOptions.cs`);
- every user token the gateway mints carries it as `sub`, for the service the route belongs to
  (`Gateway/InternalTokens/InternalTokenIssuer.cs`), and a service token made on a user's behalf carries it too;
- Identity's internal session contract carries it (`SessionAccount`, `ValidateSessionRequest`).

What is kept clean of it, and what the tests actually check:

- **The browser never receives it.** `/bff/session` answers with whether there is a session and the display name
  only (`Gateway/Sessions/SessionEndpoints.cs`).
- **No public or account API response carries it.** `AccountServiceModel` is address, name and roles; a test asserts
  the model has no id property and that a serialized response does not contain the subject.
- **No integration event carries it.** Identity publishes nothing at all (`events-v1.json` is `[]`).
- **Nothing writes it to another product.** `PantryFamilyAccount` is the only way a subject is spelled for one, and
  nothing calls it outside its own tests yet.

So PC-40's accepted costs — the creation-time leak, and that the id can never be re-keyed — **already apply within
the platform**, and the reservation extends them to whatever a sibling is later told. That is the cost of the choice,
not a new exposure introduced here.

B-13 and PC-12 are **not** superseded. Until the record that designs linking exists, these still hold, as
`.claude/rules/auth.md` states them:

- No OIDC or OAuth authorization server, no OpenIddict, no OAuth clients, no refresh tokens.
- No product reads another product's user tables.
- No cookie is shared across products or scoped above a host.

The baseline's open item **O-01** (NF-08's "OAuth 2.0 / OIDC" wording against B-13) is unaffected: its resolution
stands, and this record is not the superseding one it anticipated, because no authorization server is being built.

## Smaller decisions

- **`ProductName` is `"pantrycooks"`**, so a link record says which product a subject belongs to. A subject is
  unique only within its product: the same `Guid` could exist in PantryPress by coincidence, so a link is always a
  pair of (product, subject).
- **Upper case is the one tolerance** when reading a subject, so a sibling that upper-cases the value it was given
  still resolves to the same account. Padding, braces, parentheses and the undashed form are refused.
- **The empty `Guid` is not a subject**, so a default-valued field cannot be mistaken for an account.
- **PC-34 is corrected, not superseded.** Its conclusion ("nothing to reuse") holds. Two details were loose:
  PantryPress's rejection of a shared account lives in BIZ-010 and in ADR 0015's *context and rejected options*,
  not in an identity ADR's decision, and it considers only PantryPress and CreatorPantry — **PantryCooks has never
  been in scope of any PantryPress record**. CreatorPantry's B-13 says nothing at all about cross-product sign-on;
  its only forward-looking note is about mobile and third-party clients.

## Known gaps, accepted for now

- **No link exists**, so PF-01's "one account" is reserved and designed, not delivered. Each product still signs its
  own users in.
- **An unconfirmed address can be squatted, so a confirmation flag is weaker proof than linking needs.** Found by
  `@integration-reviewer` reading this change; it predates RP.0.6 and is not introduced by it. Someone registers
  `victim@example.com` with a password of their own. The victim's own sign-up gets the same "check your email"
  answer and creates nothing (non-enumeration, by design), and a resend-confirmation request mails a **live link for
  the squatter's account** to the victim's mailbox. The victim clicks it, the squatter's account becomes confirmed,
  and the squatter can sign in until the victim resets the password — which does recover the account, because a
  reset only ever goes to a confirmed address and rotates the security stamp. The link scheme must therefore not
  treat "confirmed" as "owned": the linking record needs a fresh proof of mailbox control at link time, and should
  reconsider sending a confirmation link to an address whose account the requester may not own. Worth fixing in
  Identity on its own merits, which is RP.0.8's or a hardening prompt's call, not this record's.
- **No change-of-address flow** in any of the three products, so a link could not survive an address change. PC-39
  makes it a prerequisite of the linking record. When one is built it must set `UserName` and `Email` together, or
  `UserNameIndex` keeps the old address blocked, and it must map the collision `DbUpdateException` that
  `AccountRepository` maps only on creation today.
- **No audit log yet** for a link or unlink: the admin audit log is RP.3.1's, and PC-39's audit requirement lands
  with the linking record.
- **The subject leaks creation time and cannot be re-keyed** (PC-40), accepted by the owner.
- **The siblings need work PF-01 cannot do from here.** PantryPress needs an outbound author identity and the
  amendment of BIZ-010 and ADR 0015; CreatorPantry needs a stable creator identity, a published-author projection
  and the unique address index. Each is that product's own record to write.
