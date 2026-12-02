# Authentication and Authorization

PantryCooks is web-first. The Angular browser client uses the YARP BFF and receives only a secure session cookie. It
does not receive or store bearer tokens. Anonymous visitors read public pages without a session.

## Identity

- ASP.NET Core Identity owns users, credentials, recovery, lockout and platform role assignment. Accounts are
  local — an email address and a password — with no external login (Google, Apple): the owner's decision for RP.0.5
  (`docs/architecture-decisions/rp-0-5-identity.md`, PC-31). Adding one is a new decision record.
- Platform roles: `Moderator`, `Editor`, `TestKitchen`, `PlatformAdmin`. Each is assigned explicitly and audited;
  none implies another.
- Household authorization is always derived from `HouseholdMembership` (`.claude/rules/tenancy.md`).
- Support impersonation or administrative access to private data requires a separate audited design; never infer it
  from a platform role.
- There is no multi-factor authentication, for any account or platform role: the owner's decision for RP.0.5
  (PC-32), which sets aside NF-08's "MFA for admins". Platform roles are protected by their explicit, audited
  assignment and by the session's revalidation. Adding MFA is a new decision record.

## Pantry family identity (PF-01)

The baseline copies CreatorPantry's B-13: each Pantry product owns its own Identity store and gateway-signed token,
and there is **no OIDC authorization server**. One account across PantryPress, CreatorPantry and PantryCooks is
**one identity, not one sign-in**: accounts are linked by verified email and every product keeps its own credentials
(`docs/architecture-decisions/rp-0-6-pantry-family-identity.md`, PC-39, the owner's decision). Single sign-on would
need an authorization server, which is a later decision record of its own.

- An account's **family subject** is its own `AccountId` (PC-40), written and read only through
  `PantryFamilyAccount` in `PantryCooks.Identity.Contracts`. It is assigned once at registration, never moves and
  is never reissued; a link is always a pair of (product, subject), since a subject is unique only within its
  product.
- A link is the user's explicit act: `EmailConfirmed` on both sides, signed in to both products, confirmed by email
  to each address, revocable and audited. Never inferred from a matching address, and never made by a job or an
  import. One address belongs to one account — confirmed or not — enforced by the database (PC-41).
- **A confirmation flag is not proof of ownership.** An unconfirmed address can be squatted, and a resend request
  mails a live link for whatever account holds the address, so a confirmed account is not necessarily its address
  owner's (RP.0.6, "Known gaps"). Linking needs a fresh proof of mailbox control at link time.
- A link record lives in the linking product's own schema and carries the other product's name and subject only —
  never a credential, a security stamp, a diet or allergen, or a household.
- The subject is **the `AccountId` the platform already carries internally**: the gateway's session ticket and the
  `sub` of every user token hold it (PC-42). What stays clean of it, and must: the browser (`/bff/session` answers
  with the display name only), every public and account API response, and every integration event.
- Until the record that designs linking exists: **no subject reaches another product**, and do not add OpenIddict,
  an OIDC server, refresh tokens or OAuth clients, read another product's user tables, or scope a cookie above its
  host.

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

Moderation decisions, role changes, household member removal, account deletion, grocery account connection, payment
changes, secret rotation and destructive deletion require explicit policies and audit events.
