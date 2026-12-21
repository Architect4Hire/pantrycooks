# Authentication and Authorization

PantryCooks is web-first. The Angular browser client uses the YARP BFF and receives only a secure session cookie. It
does not receive or store bearer tokens. Anonymous visitors read public pages without a session.

## Identity

- ASP.NET Core Identity owns users, credentials, recovery, lockout and platform role assignment. Accounts are
  local — an email address and a password — with no external login (Google, Apple): the owner's decision for RP.0.5
  (`docs/architecture-decisions/rp-0-5-identity.md`, PC-31). Adding one is a new decision record.
- Platform roles: `Moderator`, `Writer`, `Editor`, `TestKitchen`, `Publisher`, `PlatformAdmin`. Each is assigned
  explicitly and audited; none implies another. `Writer` and `Publisher` arrived with the editorial workflow (AD-01,
  RP.4.1), which is the first thing that had four jobs to keep apart: a writer drafts and sends, an editor passes or
  sends back, a publisher schedules and publishes, and nobody does two of those unless somebody gave them both roles.
  `TestKitchen` is the fourth, and what it does is record a verdict on a recipe — the mark, the date and the notes —
  which no other role may write and all four may read (ED-01, RP.4.2); it writes nothing on Recipes' own routes, and
  reads them because the recipe it is about to cook is read there.
- Household authorization is always derived from `HouseholdMembership` (`.claude/rules/tenancy.md`).
- Support impersonation or administrative access to private data requires a separate audited design; never infer it
  from a platform role.
- There is no multi-factor authentication, for any account or platform role: the owner's decision for RP.0.5
  (PC-32), which sets aside NF-08's "MFA for admins". Platform roles are protected by their explicit, audited
  assignment and by the session's revalidation. Adding MFA is a new decision record.

## Pantry family identity (PF-01)

The baseline copies CreatorPantry's B-13: each Pantry product owns its own Identity store and gateway-signed token,
and there is **no OIDC authorization server**. One account across PantryPress, CreatorPantry and PantryCooks is
`docs/architecture-decisions/rp-0-6-pantry-family-accounts.md`: PC-39 (decided) links accounts with proof of both
sign-ins, by the flow the record sets out, built by the first feature that needs a link; a family OIDC provider is a
later record. Until that record, do not add OpenIddict, an OIDC server, refresh tokens or OAuth clients, and never
read another product's user tables. A matching email address never links two accounts on its own, and a link is never
a sign-in.

Every account has an `ExternalAccountId` (PC-40): random, unique, never changed or reused, and not the `AccountId`.
It is never given to another product itself: under PC-39 a linked partner gets an id derived from it for that
partner alone, so two partners cannot correlate one person. No route, contract or event carries it.

## Browser session

- The gateway owns the session and its routes: `GET /bff/antiforgery`, `GET /bff/session`, `POST /bff/sign-in`,
  `POST /bff/sign-out` (PC-35). Sign-in asks Identity's internal session route, which takes only the gateway's own
  service token, and the session is checked with Identity again every few minutes, so a password change or reset
  ends every session.
- Cookie is `HttpOnly`, `Secure`, and configured with the narrowest viable domain/path and SameSite policy.
- State-changing requests require CSRF protection.
- Redis-backed session/ticket storage when more than one gateway instance runs.
- Logout invalidates the server session and clears the cookie.
- Every sign-in starts a session under a new key, ending any the browser had (PC-38).
- Data Protection key rings kept in a database or Redis are encrypted at rest with
  `DataProtection:KeyEncryptionCertificate`; outside Development a host without one refuses to start (PC-38).
- Five wrong passwords lock an account for five minutes, a wrong current password included. Anyone who knows an
  address can therefore lock it for a while: an accepted trade-off while there is no MFA (PC-32, PC-38).
- No tokens in localStorage, sessionStorage, IndexedDB, URLs or frontend logs.
- Server-side rendering of public pages runs **without** the user's session. A signed-in visitor's personal panels
  (pantry match, save state, plan, list) hydrate in the browser from BFF calls after render; the SSR host never
  receives or forwards the session cookie.

## Gateway-to-service trust (baseline B-13, copied and extended to services)

- The gateway owns the session and attaches a gateway-signed internal token (ES256, issuer `pantrycooks-gateway`,
  audience `pantrycooks-<service>` for the service the route belongs to, lifetime ≤ 2 minutes) after stripping
  client-supplied credentials. Identity owns the user store and the session's sign-in; the gateway owns the cookie
  and the signing key.
- **Every service** validates only that token, for its own audience, with the gateway's public key (BuildingBlocks
  auth). The private key never leaves the gateway.
- **Service-to-service calls** carry a `token_use=service` token for the callee's audience, minted by the gateway's
  internal token endpoint for the calling service's own identity (a per-service Aspire secret). A call made on a
  user's behalf also carries the user's account id as a signed claim, never a plain header. Internal routes accept only
  service tokens.
- Event consumers act as the service, not as a user; the account or household in a message is revalidated.
- Product routes accept only `token_use=user` tokens. Internal session routes (`/api/v1/internal/**`) accept only
  the gateway's `token_use=service` token and are never proxied from browsers.
- The SSR host calls public API routes with a `token_use=service` token scoped to anonymous public reads, or with no
  token where the route is `[AllowAnonymous]`; it never acts as a user.
- Every service's controller actions require an authenticated user (`MapAuthenticatedControllers`); public reads opt out
  explicitly with `[AllowAnonymous]`.
- Machine operations use hashed, rotatable API keys on explicit `ops` routes only; they never act as a user.

## Authorization

- Policies verify active household membership and the minimum household role, or the platform role.
- Data-dependent authorization remains in Business (author of a review, owner of a household).
- Return 404 when disclosure of a household, a draft or a private profile would leak its existence.
- Background jobs record the initiating account when relevant, but execute through a validated service identity
  and household or account context.

## Sensitive operations

Who joined, left, was removed from or was handed a household is a row of `household.HouseholdActivity`, written in the
change's own transaction (RP.5.1, PC-411). It is the members' own doing, so it is not in the admin audit log.

Moderation decisions, editorial workflow transitions, role changes, household member removal, account deletion,
grocery account connection, payment changes, secret rotation and destructive deletion require explicit policies and
audit events.

Every admin and moderator action is recorded in the admin audit log (RP.3.1, AD-09,
`docs/architecture-decisions/rp-3-1-admin-audit-log.md`): one row in the recording service's own schema, written by
the transaction that writes the change, append-only at the database, and naming the account and the platform role it
was taken in. The actions are declared in `AdminAuditActions` and nowhere else; an undeclared one throws. Each
service answers its own slice at `GET /api/v1/admin/<service>/audit`, which **only `PlatformAdmin`** may read — a
moderator's own actions are not a moderator's to review. An account's deletion clears the actor and keeps the
action.
