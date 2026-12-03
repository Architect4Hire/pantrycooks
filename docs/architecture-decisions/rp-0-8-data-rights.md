# RP.0.8 Consent, Data Export and Account Deletion Decisions

Decisions taken while building consent, the data export and account deletion in the Identity service (RP.0.8, AC-05,
NF-09). They extend [`rp-0-7-preferences.md`](rp-0-7-preferences.md) and continue its numbering. Where the owner
chose, the record says so.

Date: 2026-12-03.

| ID | Decision | Status |
| --- | --- | --- |
| PC-47 | Consent purposes with versioned wording, and an append-only record | Decided |
| PC-48 | A visitor's answer lives in a first-party cookie and is carried to the account at sign-in | Decided |
| PC-49 | Diets and allergens are kept only with explicit consent; withdrawing it erases them | Decided by the owner |
| PC-50 | An export is an operation whose archive is built when it is downloaded | Decided by the owner |
| PC-51 | Deletion is immediate, confirmed with the password, and leaves a tombstone | Decided by the owner |
| PC-52 | Every table is on its service's account-data list, and a guard fails on one that is not | Decided |
| PC-53 | How the next service joins the export and the deletion | Proposed |
| PC-54 | The consent banner's bar is a library part | Decided |

## PC-47 Consent purposes with versioned wording, and an append-only record

Consent is asked for two things (`Managers/Consent/ConsentPurposes.cs`, served at
`GET /api/v1/account/consent-policy` to anyone):

| Key | Asked by | What it allows | Without it |
| --- | --- | --- | --- |
| `analytics` | the banner | RP.0.11's funnel events carrying an identifier | anonymous counts only |
| `sensitive-preferences` | the preferences page | keeping the account's diets and allergens (PC-49) | they are not kept |

**There is no advertising purpose.** The design shown before implementation had one (an identifier sent to the ad
network, for RP.4.7). The review pointed out that asking consent to it asks consent to sharing personal data, which
this prompt's restriction and NF-09 rule out; and nothing would use it yet. It was taken out. Whether display ads may
ever send an identifier is **the owner's call, made in RP.4.7** (`.claude/rules/commerce.md` already says consent
decides it); adding a purpose then is not a breaking change, and the banner asks for it the next time.

Strictly necessary storage — the session, the antiforgery token, the theme and the consent cookie itself — is said in
the banner and is not a choice.

- **Each purpose has a version of its wording.** A decision names the version the person was shown; one naming an
  older version is refused with `account.consent.outdated.conflict` (409, retry `reread`) and nothing is recorded, so
  no one is recorded as agreeing to words they never saw. Raising a version makes every earlier answer `unset`, and
  the banner asks again.
- **States**: `unset`, `granted`, `denied`. **Unset behaves as denied** everywhere.
- **The record is append-only** (`identity.ConsentRecords`, account-owned, query-filtered): purpose, version, yes or
  no, where it was made (`banner`, `settings`, `visit`, `preferences`) and when. The answer is the latest row. A
  decision that repeats the current answer adds no row, so the browser's re-sending at sign-in cannot flood it.
- **Routes**: `GET` and `PUT /api/v1/me/consent`, for the session's own account; a service token acting for an
  account is answered not found, as the preferences routes answer it.
- **Nothing is published.** No service reads consent yet. RP.0.11 decides how analytics learns it.

## PC-48 A visitor's answer lives in a first-party cookie and is carried to the account at sign-in

A visitor who is not signed in has no account to record against, and the server must not make an identifier to hold an
answer about not being identified. So:

- The banner's answers live in `pc-consent`, a first-party cookie the browser writes: `analytics.1=y`,
  keyed by purpose **and version**, so an answer to older words is never read as one to new words. No identifier, a
  year's `Max-Age`, `SameSite=Lax`, `Secure` over HTTPS. It is strictly necessary storage: it holds the choice itself.
- The banner is drawn **in the browser only**, after the page: the SSR host receives no cookie (`gateway.md`), and a
  server-rendered page is the same for every visitor. Held to the window, it shifts nothing (CLS).
- At sign-in, the account's answers win and rewrite the cookie; a banner purpose the account has never answered takes
  the visit's answer, recorded with source `visit`.
- **Global Privacy Control** changes the banner's words, not its defaults: every purpose already starts off.
- The banner's "Accept all" and "Reject all" are the same button, side by side; "Choose" shows a switch for each
  purpose, every one off. The signed-in privacy page (`/app/account/privacy`) changes them at any time.

## PC-49 Diets and allergens are kept only with explicit consent; withdrawing it erases them

Allergies can be health data (GDPR Article 9), and NF-09 treats diets and allergens as sensitive. **The owner chose
explicit consent** over a notice alone:

- A preferences save carrying any diet or allergen is refused with `account.preferences.consent_required` (400) unless
  the account's current answer to `sensitive-preferences` is yes. Dislikes, skill, units and household size need no
  consent, and emptying the two lists never does.
- The preferences page asks in the server's words, with one box. Ticking it records the consent (source
  `preferences`) before the save; unticking it saves the two lists empty and then withdraws.
- **Withdrawing erases them** — in the same transaction as the decision, from any route — and moves the preferences'
  version on, so a page still holding the old lists cannot save them back.
- **A withdrawal always moves the preferences' version on**, making an empty row when there is none, so a save that
  checked the consent before a withdrawal committed is refused as stale whichever commits first (review, W1).
- The migration clears the diets and allergens of rows saved before this prompt — no account had consented, and
  nothing is deployed — so the rule holds from the first row.

## PC-50 An export is an operation whose archive is built when it is downloaded

**The owner chose** the operation shape (`.claude/rules/api-contract.md`, "Long-running operations") with no stored
copy:

- The operation is its own resource, `/api/v1/me/data-exports/{id}`, rather than `api-contract.md`'s example
  `/api/v1/me/operations/{id}`: no generic operations resource exists yet, and an export's archive is a sub-resource of
  it. A generic resource, when one is built, can point here.
- `POST /api/v1/me/data-exports` answers `202` with the operation and its `Location`; `GET` lists the newest ten and
  reads one; `GET …/{id}/archive` returns the zip (`application/zip`, `Content-Disposition: attachment`,
  `Cache-Control: no-store`). Today it is `ready` at once; when another service contributes, it may be `pending` first,
  and no client changes.
- **No copy is stored.** `identity.DataExports` holds when it was asked for and until when it may be downloaded (seven
  days); the archive is built from what the account holds when it is downloaded. Asking again within an hour answers
  the same export; asking anew clears this account's expired ones. An expired export is
  `account.data_export.gone` (410); another account's and one that never existed are the same 404.
- **The archive**: `README.txt`, `manifest.json` (format version, time, services, files), and
  `identity/account.json` (email, display name, confirmed, created, roles), `identity/preferences.json`
  (`"saved": false` when nothing was saved), `identity/consent-history.json` and `identity/data-exports.json`.
- **Withheld, each with its reason in the account-data list (PC-52)**: internal ids, `ExternalAccountId` (PC-40: no
  route carries it), the normalized copies of the address, the password hash, the security and concurrency stamps,
  the lockout fields, the never-collected phone fields, and the link cooldown bookkeeping.

## PC-51 Deletion is immediate, confirmed with the password, and leaves a tombstone

**The owner chose immediate erasure** over a grace period:

- `POST /api/v1/account/deletions` with the current password. A wrong one counts toward lockout, as a password change's
  does (RP.0.5), and deletes nothing; a locked account is answered as a wrong password.
- In one transaction, Identity deletes the account's consent records, exports, preferences, role assignments and the
  account itself, then its idempotency records and sent outbox messages (`TransportDataErasure`; an unsent message is
  left to go), and writes `identity.AccountDeletions`: the opaque account id, when it was asked for and when it was
  completed. Nothing personal; it shows the erasure happened and is what other services' answers will be matched to.
- The address is free to sign up again at once. The browser signs out; any other device's session fails its next
  check with Identity, within `RevalidationInterval` (five minutes), the bound a password change already has.
- The page asks for the password and an "I understand"; `ConfirmService` does not exist yet (RP.0.4's known gap).

## PC-52 Every table is on its service's account-data list, and a guard fails on one that is not

`AccountDataTable` (`BuildingBlocks.Persistence`) says, for one table, what an account's deletion does to it
(`Delete`, `Retain` with a reason, or `NotAccountData`), why, and what the export carries: its file and
every column, exported or withheld with a reason — or why it is not exported. `TransportDataErasure.Tables` lists the
three transport tables every service has.

`AccountDataCoverage.Violations<TContext>(tables)` (`BuildingBlocks.Testing`) reads the context's relational model and
fails when:

- a mapped table is not on the list, or a listed one is not mapped;
- a table whose entity is `IAccountOwned`, or that has an account key (`AccountId`, `UserId`, `…AccountId`) or a
  personal column (an address, a name, a phone or network address), is listed as holding no account data;
- an `IAccountOwned` table is anything but deleted, or a retained table keeps a personal column — only a tombstone
  keyed by the opaque id may be retained (review, B1). There is no "anonymize" until something needs it and code does
  it;
- account data is neither exported nor says why not;
- an exported table has a column that is neither exported nor withheld, or names one it does not have.

Identity's list is `IdentityAccountData.Tables`; its guard is `AccountDataCoverageTests`. `AccountDeletionTests` then
counts, table by table, every row still naming an erased account, and fails if the list names a deleted table it does
not count; `DataExportTests` finds every exported column's property, with a value, in its file. Each was checked by
breaking it: a table taken off the list, and the transport erasure skipped.

**Every service that adds a table adds it to its list in the same change**, and every service's guard tests run the
check (`.claude/rules/tenancy.md`, "Persistence").

## PC-53 How the next service joins the export and the deletion

Proposed, for the first service that stores account data (Recipes' recipe box, RP.1.19, or Household, RP.5.1). Nothing
is built: the emulator refuses `identity-events` until something subscribes to it (PC-18), and an event no one reads
is dead code.

- **Deletion**: Identity writes `Identity.AccountDeletionRequested.v1` (the account id only) to its outbox in the
  erasure's transaction, and leaves `AccountDeletions.CompletedAt` unset. Each service that holds account data
  subscribes, erases through its own account-data list, and publishes its own `<Service>.AccountDataErased.v1`;
  Identity marks the deletion complete when every service on its list has answered. Identity erases its own rows
  at once, as now: the person's sign-in and address are gone the moment they ask.
- **Before publishing**, Identity's erasure also deletes the account's unsent outbox messages except the erasure event
  itself (today it keeps unsent ones, and Identity publishes nothing).
- **The archive's words** ("everything PantryCooks holds") stay true only while every service holding account data
  contributes; the joining service adds its part in the same change.
- **Export**: the operation becomes `pending` until each service has contributed its part. How a part travels (a blob
  in the service's own container, referenced by event; or a synchronous internal read at download, one hop each) is
  decided then, against the archive's size.

## PC-54 The consent banner's bar is a library part

The page contract fails a feature stylesheet that positions anything against the window (`drawer` rule), and a banner
that shifts the page fails Core Web Vitals. So `PcConsentBarComponent` (`pc-consent-bar`) joins `@pantry-cooks/ui`: a
named region fixed to the window's bottom, its own heading, projected words and `[pcConsentBarActions]`. It is not a
dialog — it traps nothing, and the page stays usable — and while it is shown the document's `scroll-padding-bottom` is
its height, so a focused control is never hidden under it (WCAG 2.2 2.4.11). `placement="inline"` draws it where it
stands, for the showcase. The words and what an answer does are the feature's (`core/consent/`).

## Review

`@architecture-reviewer` read the change after it was built and found one blocker and nine warnings. Fixed: the guard
let an account-owned table be retained or "anonymized" (B1), and missed personal columns (W8); a save could pass the
consent check just before a withdrawal committed (W1); the privacy page could say "Saved." when nothing was recorded
(W2); the advertising purpose asked consent to sharing (W3); exported columns were not checked against the archive
(W6); rows saved before consent existed kept their lists (S3); the operation route's deviation is recorded (S8).
Recorded here rather than changed: `[OperationLimit]` (W5), the written-out erasure (W7), unsent outbox rows and the
archive's words (W9, W4, under PC-53), two concurrent exports (S1). Not taken: an injected archive writer (S2), since
it is a pure function of its input; a degraded consent box on the preferences page (S5), because a page that cannot
read the consent must not save diets and allergens empty; an explicit platform check in the banner (S6), since it
draws only once `ConsentService.start`, which is browser-only, has read the policy.

## Known gaps, accepted for now

- **No `[OperationLimit]`.** `.claude/rules/backend.md` asks for one on a route that renders an export, but
  `LimitedOperation` does not exist yet. The export routes sit behind the gateway's `account` rate limit (30 a minute
  per address), and the hour's reuse window bounds the rows.
- **No audit event** for a deletion beyond the tombstone and a log line: the admin audit log is RP.3.1's.
- **No proof of a visitor's consent on the server**, by design (PC-48).
- **No public privacy notice.** The banner links to the signed-in privacy page; the legal text is the owner's to write.
- **A queued account email still goes** if the account is erased while it waits in Identity's in-memory queue.
- **The erasure's statements are written out, not generated from the list**; `AccountDeletionTests` holds them to it
  table by table.
- **Two concurrent export requests can make two exports**; both are harmless, and the reuse window answers the next.
- **A raised `sensitive-preferences` version** makes stored diets and allergens unconsented until the person answers
  again; whoever raises it decides what happens to them meanwhile.
