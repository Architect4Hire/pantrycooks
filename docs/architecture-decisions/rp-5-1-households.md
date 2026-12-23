# RP.5.1 — Households

*Requirement AC-02. Builds on RP.0.5 (AC-01, accounts), and creates the Household service.*

Decisions taken while building the household: the tenant that shopping lists, meal plans and the pantry will belong to.
The rules the prompt exists for are that **every shared query is filtered by household and tested for isolation**, and
that **only the owner removes members**. They continue the numbering of [`rp-4-7-display-ads.md`](rp-4-7-display-ads.md).
The owner was shown the tenancy rule and the invite flow before implementation and chose on four questions.

Date: 2026-12-21.

| ID | Decision | Status |
| --- | --- | --- |
| PC-407 | A personal household is its account's alone: nobody is invited into it, and nobody leaves it | Decided by the owner |
| PC-408 | One household to a request, entered from the slug and the caller's own membership; the slug is random | Decided |
| PC-409 | An invitation lets in one person, once, for a week, whoever opens it first | Decided by the owner |
| PC-410 | People are known by a name they choose in each household, never by an account id or an email address | Decided by the owner |
| PC-411 | One owner at a time, who hands over before leaving; a deleted owner's household passes to its longest-standing member | Decided by the owner; the second half decided here |
| PC-412 | Household sends its own invitation email until Notifications exists, through one shared mail building block | Decided |
| PC-413 | `Identity.AccountRegistered` makes the personal household, and the first read makes it for anybody who has none | Decided |

```text
Household  household.Households           id · slug · name · kind · personalAccountId? · memberCount · version
           household.HouseholdMembers     id · householdId · accountId · role · displayName? · joinedAt
           household.HouseholdInvitations id · householdId · tokenHash · invitedEmail? · expiresAt · acceptedAt? · cancelledAt?
           household.InvitationsMade      accountId · madeAt          what the daily allowance is counted from
           household.HouseholdActivity    who joined, left, was removed, was made owner, and who did it
           household.HouseholdAccountErasures                         the tombstone of a deleted account
           GET · POST  /api/v1/households
           GET · PUT   /api/v1/households/{householdSlug}
           PUT  …/members/me · DELETE …/members/{id} · POST …/members/{id}/make-owner · POST …/leave
           POST …/invitations · DELETE …/invitations/{id}
           POST /api/v1/me/household-invitations/preview | accept
           consumes Identity.AccountRegistered.v1, Identity.AccountDeletionRequested.v1
           publishes Household.AccountDataErased.v1
Identity   publishes Identity.AccountRegistered.v1 · waits for Household's answer to a deletion
Web        /app/households · /app/households/{slug} · /app/households/join
```

## PC-407 The personal household

**The owner's decision**, keeping what PC-04 and `tenancy.md` already said. The alternative was to let it be shared by
inviting somebody, which means fewer households and also means that whatever was already in it is shown to whoever joins.

The cost is stated: someone who starts a pantry alone and shares later has two households. Moving things between them is
no requirement's yet.

## PC-408 Entering a household

Everything `IHouseholdOwned` has a global query filter on the household the request **entered**. There is one way in,
`IHouseholdAccessFacade.EnterAsync`, which finds the slug among the session account's own memberships. The `HouseholdRoute`
attribute calls it before a route's body is read, so somebody who is not in a household gets the same 404 whatever they
send. A test fails on a route that names a household without it.

- **Before entering**, a request sees its own memberships and the households they are in, and nothing else. That is how it
  finds one to enter, with no filter turned off.
- **After entering**, it sees that household alone. The caller's place in every other household is hidden too, so a feature
  that forgets a `Where` cannot mix two.
- **A second household in one request is refused.**
- **Writes are guarded as well as reads:** a row for a household the request has not entered throws.

A member who asks for what only the owner may do is answered 403, because they already know the household is there.

**The slug is random**, twelve characters with no vowels, and never changes. One made from the name would put a family's
name in browser histories and logs, and go stale at the first rename.

Three files read past the filter, listed with how often and why in `BulkOperationBoundaryTests`: the erasure, the one row a
token opens (with the sweep), and whether an account has its personal household yet.

## PC-409 Invitations

**The owner's decision:** good for whoever opens it first, once, for seven days. Binding an emailed one to its address was
the alternative. It fails for anybody who signed up with another address, and would have needed a call to Identity.

- The token is 256 random bits. Only its SHA-256 is stored, and it is told once.
- It travels in the link's **fragment**, which no browser sends to a server, and in request **bodies**. The page takes it
  out of the address bar at once. It has no guard, because the guard would copy the token into the sign-in page's query
  string; it holds the token in memory while somebody signs in.
- Used, cancelled, expired and never made are **one answer**, which says nothing about any household.
- Opening a link to a household you are already in uses nothing up.
- **Handing over cancels what was waiting**: an invitation is the owner's to make, and an old owner still knows the links.
- The emailed address is there so the owner can tell one waiting invitation from another. It is cleared when the invitation
  is used or cancelled, and an hourly sweep deletes the row once it has expired.

An invitation is an email to somebody who did not ask for one. So an account makes 20 a day, counted from rows of its own
that closing a household does not reset; the subject carries nothing anybody typed; and neither a household's name nor a
member's may hold a web address, a line break or a hidden character.

## PC-410 Names

**The owner's decision.** Asked when somebody creates or joins a household, filled in with their account's name, and
changeable. So nothing is asked of Identity, and no event carries a name. A member is named in a request by a member id,
which means nothing outside that household.

Only the owner is told who has been invited: a member would otherwise read an address nobody gave them.

## PC-411 One owner

**The owner's decision:** the owner makes somebody else the owner, then leaves. A unique index allows one owner to a
household. The last person out closes the household, with everything in it, and the page says so before it asks.

**When an owner's account is deleted there is nobody to ask**, and a deletion cannot be refused, so the household passes to
whoever has been in it longest.

`MemberCount` is moved by one conditional `UPDATE` that begins every change to who belongs. It is therefore the household's
lock too: two people cannot both take the last place, and nobody joins a household as its last member closes it.

Each change is a row of `HouseholdActivity`, which is the audit event `auth.md` asks for. It is not the admin audit log:
that is what staff did (PC-309). Nothing reads it yet.

## PC-412 Email

Invitations go through the `mail` server from Household itself, as account email does from Identity (PC-33), and are sent
within the request so the owner is told the truth: if the email could not be sent they are given the link instead.

The rule that credentials never cross an unencrypted connection now has two services depending on it. It moved out of
Identity into `PantryCooks.BuildingBlocks.Mail` rather than being copied. What an email says stays each service's own.

## PC-413 When the personal household is made

Identity writes `AccountRegistered` in the transaction that creates the account, carrying the opaque id and an instant.
Household makes the personal household from it. **The first read makes one too**, which covers every account that existed
before this service and anybody faster than the message.

A tombstone stops a late registration, or a session that outlives its account by a few minutes, from giving a deleted
account a household again.

## Review

`@household-isolation-auditor`, the prompt's own `UTILIZATION`, and `@service-boundary-auditor`, which the add-service
skill names, found **no leak and no blocker**. Taken from them:

- **An owner could hand the household to themselves**, which changed nothing and cancelled everybody they had invited.
- **Joining twice at once could answer a 500**, or say the invitation was used to the person who had just used it.
- **A burst of requests could pass the daily allowance** of invitations. It is counted again under the household's row.
- A web address in a name could be written with an East Asian full stop; a handler's work that threw was not rolled back to
  its own savepoint; and the list of files that read past the filter now counts how often each does.

**Not taken**, with the reason:

- **"An erasure can still miss a request in flight."** It cannot. Each side was run on SQL Server with the other's
  transaction held open: it waits, then does the right thing, with snapshot isolation off and on.
- **"An unconfirmed account can send invitations."** It cannot sign in. It does have an empty personal household, because
  the account exists.
- **A limit on emails to one address across accounts, and a list of people who want none.** Worth having, and
  Notifications' to own: see the gaps.
- **The number of households an account may be in is not counted again when one is written**, so requests sent together can
  pass ten by a few. It is a courtesy to the reader of the list, not a protection.

`@architecture-reviewer`, which the skill also names, was not run: the boundary audit covered the layers.

**Found by running it on a real SQL Server**, and invisible on SQLite: with read-committed snapshot on, which is Azure
SQL's default, an account erased while it was joining a household kept its place there. A read does not wait for the other
transaction in that mode, so each side missed the other. Both now touch the row with an update, which does wait.

## Verification

- Household **70** tests, Identity **165**, Platform **279**, BuildingBlocks 217; the web's **629** app specs and 624 library
  specs; the page contract with no new rule and no new exemption; a clean build of both bundles.
- **On a real SQL Server 2025**, in a throwaway container, with read-committed snapshot off and then on: the migration, and
  15 checks each time, most of them races. Fifteen requests make one personal household; twelve people on one link let in
  one; eight invitations to two places let in two; an account erased while it joins, creates and lists leaves nothing.
- **In a browser**, against the real API, that database and a real mail server, with a stand-in for the gateway: two people,
  from the emailed invitation to the goodbye. Light and dark, at 1280px, 390px and 320px, with nothing wider than the
  window and every target at least 44px. The token was in no address the browser asked a server for.

## Known gaps

- **`HouseholdJourneyTests` compiles and has never run.** The whole AppHost beside a developer's live one needs more memory
  than the machine had free, so the emulator, the outbox dispatcher and the real gateway are unproven for this service.
- **An account deletion already waiting when this ships waits for Household too**, which was never sent the request. Every
  service that joins that workflow has the same gap (PC-53); such a deletion needs its request published again.
- **Nothing is shared yet.** The page says a household shares its lists, plans and pantry; RP.5.2 brings the first of them.
- **There is no household switcher in the header.** It arrives with the first page that belongs to a household.
- **A new account loses its place**: confirming an address opens a new tab, so an invited person opens the link again. The
  page says so.
- **An invited person's address stays for up to a week** if they never answer, and their own account's deletion cannot
  find it, because an address is not an account id.
- **A household's data is not in the data export**, as every service but Identity's is not (PC-53).
- **Nothing limits how many accounts invite one address**, and a person cannot ask never to be invited again.
- **No `[OperationLimit]`**, as every prompt since RP.0.8 has recorded.
