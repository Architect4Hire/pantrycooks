# RP.0.5 Sign-up and Sign-in Decisions

Decisions taken while building the Identity service and the gateway's browser session (RP.0.5, AC-01). They extend
[`baseline.md`](baseline.md) and the records of RP.0.2 to RP.0.4, and continue their numbering. Where the owner
chose, the record says so.

Date: 2026-12-02.

| ID | Decision | Status |
| --- | --- | --- |
| PC-31 | Local email-and-password accounts only; no Google or Apple sign-in | Decided by the owner |
| PC-32 | No multi-factor authentication anywhere | Decided by the owner |
| PC-33 | Identity sends account email over SMTP; Mailpit locally | Decided by the owner |
| PC-34 | Identity is built here, copying CreatorPantry's session and account code | Decided by the owner |
| PC-35 | The gateway owns the session and turns it into a user token per service | Decided |
| PC-36 | ASP.NET Core Identity on the schema-aware context | Decided |
| PC-37 | Every service publishes and snapshots its OpenAPI document | Decided |
| PC-38 | What the integration review changed, and what it accepted | Decided |

## PC-31 Local email-and-password accounts only; no Google or Apple sign-in

AC-01 asks for sign-up and sign-in "with email, Google and Apple", and `CLAUDE.md` and `.claude/rules/auth.md` said
the same. The owner chose local accounts only: an email address, a password, a confirmed address. There is no
external login, no OAuth client and no provider secret, and Identity's `AspNetUserLogins` table does not exist.
Adding Google or Apple later is a new decision record, not a configuration switch; it would add the external-login
table, provider credentials as Aspire parameters and the account-linking rule this record does not need to make.

`CLAUDE.md` and `.claude/rules/auth.md` are amended to say so. `docs/requirements/requirements.md` is the owner's
document and is left as written; AC-01's Google and Apple sign-in is recorded here as set aside.

## PC-32 No multi-factor authentication anywhere

AC-01 asks for MFA "available to everyone and required for admin roles", NF-08 for "MFA for admins", and
`.claude/rules/auth.md` required it for every platform role. The owner chose no MFA in the system at all: not offered
to an account, not required of a platform role. There is no authenticator key, no recovery code and no
`AspNetUserTokens` table. The platform roles (`Moderator`, `Editor`, `TestKitchen`, `PlatformAdmin`) are seeded and
protected by their explicit assignment and by the session's revalidation, which picks up a role removed within the
revalidation interval. `.claude/rules/auth.md` is amended; adding MFA is a new decision record.

**Consequence:** a platform role's power rests on one password. The owner accepted this for now; the record that
adds MFA should do so before a moderation or editorial role is given to anyone outside the team.

## PC-33 Identity sends account email over SMTP; Mailpit locally

Confirmation and reset links need email before the Notifications service exists. `.claude/rules/messaging.md` puts
an email on Notifications' queue as a command. The owner chose Mailpit for now: Identity sends its three account
emails (confirm your address, reset your password, your password was changed) itself, over SMTP with MailKit, to the
`mail` connection string, behind its own `IAccountMessageGateway`.

- The AppHost runs Mailpit (`CommunityToolkit.Aspire.Hosting.MailPit`, 17.0.0) as `mail`, gives it to Identity alone,
  and gives Identity the gateway's address for the links. Mailpit keeps every message and shows it in its own page,
  so nothing leaves a developer's machine.
- A link carries the address and token in its **fragment** (`/app/account/confirm-email#email=…&token=…`), which a
  browser never sends to a server; the page reads it and removes it from the address bar.
- A message is queued after the change it is about has committed, and sent behind the request (PC-38), so a mail
  server that cannot be reached never fails or slows the change: the failure is logged by type and the person asks
  for the link again. The queue is in memory, with no retry, which is the gap the Notifications service closes.
- With credentials, the connection must be TLS (STARTTLS, or `smtps://`); a server that offers none is refused, so a
  password never crosses in clear. Mailpit, with none, uses TLS only if offered.
- Without a `mail` connection string Identity still starts, and reports every message as not sent.
- When Notifications exists, the adapter behind `IAccountMessageGateway` becomes a command on
  `notifications-requests`; no caller changes.

## PC-34 Identity is built here, copying CreatorPantry's session and account code

RP.0.5 says to read what PantryPress and CreatorPantry run and reuse it. Neither has anything to share:

- **PantryPress** has its own ASP.NET Core Identity (email and password, TOTP, its own gateway session). It runs no
  OIDC or OAuth server, and its ADR 0015 and BIZ-010 reject a shared account between products.
- **CreatorPantry** has email and password only, as a module of its single API, with no external login and no MFA.
  Its gateway session is the B-13 design this repository already follows.

So Identity is a PantryCooks service, and the code is copied, not shared: CreatorPantry's gateway session (Redis
ticket store, `__Host-` cookie, security-stamp revalidation, antiforgery, sign-in at the gateway), its internal
session routes and its account rules (NIST password length, five-strike lockout, one answer for an unknown address, a
wrong password and a locked account; an unconfirmed address said only after the right password; a reset link only to
a confirmed address). Built new: the service itself, rate limits on every account route (CreatorPantry left
registration and reset unlimited), a resend-confirmation route, and the password-reset and change-password pages.
One account across the Pantry family remains RP.0.6's record (PF-01).

## PC-35 The gateway owns the session and turns it into a user token per service

- **Its own routes.** `GET /bff/antiforgery`, `GET /bff/session`, `POST /bff/sign-in`, `POST /bff/sign-out`. Sign-in
  asks Identity's `POST /api/v1/internal/sessions` with a service token the gateway mints for itself (subject
  `service:gateway`, audience `pantrycooks-identity`); Identity's facade accepts that route from the gateway alone, as
  itself, and answers anything else as not found. Every sign-in starts a session under a new ticket-store key
  (PC-38). The HTTP client has no retries, so a wrong password is never counted
  twice toward lockout.
- **The cookie.** `__Host-pantrycooks-session`, `HttpOnly`, `Secure`, `SameSite=Strict`, `Path=/`, holding only a
  session id. The ticket lives in Redis under `gateway:session:`, sliding eight hours inside an absolute seven days,
  and the cookie's Data Protection keys under `gateway:data-protection-keys`. Every sign-in starts a new session.
- **Revalidation.** Every five minutes a request asks Identity's `…/sessions/validate` whether the account exists,
  may sign in and has the same security stamp; a password change or reset therefore ends every session within that
  interval. While Identity cannot be reached a session is kept for at most fifteen minutes unchecked; Identity
  refusing the check (401, 403, 404) ends it at once.
- **Antiforgery.** Every unsafe request to `/bff` or `/api` carries `X-XSRF-TOKEN`, which the page reads from
  `/bff/antiforgery` or the sign-in's answer, and the gateway strips before forwarding.
- **Where the session is read.** Only on `/api` and `/bff` paths. A public page, the signed-in bundle and its assets
  are answered without touching it.
- **The user token.** A YARP route that names its service in `Metadata.Service` gets, per request, a user token for
  that service's audience minted from the session; any `Authorization` a browser sent is gone first. A route with no
  service (the SSR and web hosts) gets neither a token nor the session.
- **Rate limits.** `sign-in` (10 a minute per address) on `/bff/sign-in` and `account` (30 a minute per address) on
  Identity's routes, both in `EdgePolicyOptions`. The partition is the connection address until RP.13.2 makes it
  trusted-proxy aware.

## PC-36 ASP.NET Core Identity on the schema-aware context

`IdentityDbContext` derives from `ServiceDbContext`, not from Identity's own context, and maps the three tables a
local, password-only account uses — `identity.Accounts`, `identity.Roles`, `identity.AccountRoles` — itself; Identity's
EF stores need only a `DbContext`. Account ids are `Guid`s (version 7), the opaque `AccountId` every other service will
hold. The four platform roles are seeded by the migration with fixed ids. Identity's Data Protection keys, which its
email and reset tokens are protected with, are kept in `identity.DataProtectionKeys`, so a link works on any instance
and after a restart.

EF Core's seed insert reads `[sys].[identity_columns]`, which `SchemaOwnershipTests` refused as another schema. The
guard now allows exactly that read of SQL Server's own catalog, and nothing else in `sys`; a test in
`BuildingBlocks.Tests` holds both halves.

## PC-37 Every service publishes and snapshots its OpenAPI document

RP.0.3 left `OpenApiContractTests` to the first real route. `AddServiceApi` now registers the service's `v1` document
(`Microsoft.AspNetCore.OpenApi`) and `UseServiceApi` serves it at `/openapi/v1.json` in Development only; the gateway
routes no `/openapi` path. `OpenApiContract.Differences` in `BuildingBlocks.Testing` compares it with the reviewed
`Api/Snapshots/openapi-v1.json` (regenerated with `UPDATE_OPENAPI_SNAPSHOT=1`), without the `servers` it was served
from. `ServiceBoundaryShapeTests.Every_service_has_its_guard_tests` now requires `ProblemCatalogTests` and
`OpenApiContractTests` beside the other three, and both snapshots.

## PC-38 What the integration review changed, and what it accepted

`@integration-reviewer` read the change after it was built. Changed:

- **Key rings are encrypted at rest.** Identity's (in `identity.DataProtectionKeys`) protects reset and confirmation
  tokens, and the gateway's (in Redis) protects the session cookie; whoever reads either in the clear can forge what
  it protects. `ProtectKeysAtRest` (BuildingBlocks) encrypts both with a certificate from
  `DataProtection:KeyEncryptionCertificate`, and outside Development a host without one refuses to start. A clean
  clone still runs: in Development the ring stays readable on the developer's own machine. The deployment prompt
  supplies the certificate as a secret.
- **No request waits on the mail server.** Account email goes through an in-memory queue (`AccountMessageQueue`) to
  a background sender, so a request that sends a link and one that does not take the same time, and response time
  no longer says whether an address has an account.
- **One link of each kind a minute per account** (`AccountPolicy.LinkCooldown`, kept on the account), however many
  addresses ask, so an inbox cannot be flooded past the per-address rate limit. A request inside it gets the usual
  answer and sends nothing; an email that could not be queued gives the minute back.
- **TLS is required for SMTP with credentials** (PC-33).
- **A wrong current password counts toward lockout**, as a wrong sign-in does, so a session left open cannot be used
  to guess the password.
- **Display names refuse format characters** (a right-to-left override, a zero-width space) as well as control
  characters.
- **Sign-in always starts a new session key.** Signing in again in a browser that had a session wrote the new ticket
  under the old key, because the cookie handler that read the old cookie renews rather than stores, so the old
  cookie opened the new session. The new session is now written by a handler that never saw the old cookie. A test
  found it; the review had passed the path on reading.
- **`returnUrl` is an allowlist**: a path of ordinary characters inside the app, with an optional query and fragment.
- **Tests for the risky paths**: the staleness bound, Identity refusing a check, a second sign-in, the SMTP endpoint
  and its TLS choice, a header smuggled in a name, the queue answering at once, the cooldown and the lockout.

Accepted, with the reason:

- **Lockout can be used to lock someone out.** Five wrong passwords lock any known address for five minutes, and
  an attacker can repeat that. It is CreatorPantry's policy and the price of slowing guessing without MFA (PC-32);
  `.claude/rules/auth.md` now says so. A progressive delay per account is the change to make if it is abused.
- **Sign-in's timing is close, not identical.** An unknown address costs one hash; a wrong password costs one hash
  and a failed-attempt write. The difference is one database round trip inside a request through the gateway, and
  the answer is the same.
- **The internal token endpoint is plain HTTP**, on a port the AppHost does not expose; RP.0.3 recorded it, and the
  deployment prompt puts TLS or a private network on it.

## Smaller decisions

- **Routes.** Identity's are resources under `/api/v1/account`: `registrations`, `email-confirmations`,
  `email-confirmation-requests`, `password-reset-requests`, `password-resets`, `password-changes`, and `GET` the
  account itself. The four anonymous ones always give the same answer for a well-formed request.
- **A reset unlocks.** A completed password reset also clears a lockout, since it proves the person reads the
  address.
- **The pages.** Sign in, sign up (which becomes "Check your email" with a resend), confirm email, forgot password,
  reset password and change password sit under `/app/account/…`, client-rendered, in an `AccountFrameComponent`
  (`main`, the gutter, the reading width) because there is no signed-in shell yet. The start page says who is signed
  in. `SessionService` is the only code that calls `/bff`; `gatewayInterceptor` puts the antiforgery token on unsafe
  requests and fetches a new one once when the gateway refuses it.
- **The samples are gone** (PC-24): both services, their topic, routes, registrations and tests. With them goes the
  end-to-end proof of duplicate and poison delivery on the emulator; `BuildingBlocks.Tests` still covers both
  in-process, and the journey comes back with the first service that publishes (RP.5.1).

## Known gaps, accepted for now

- **No audit events.** `auth.md` asks for audited role changes; there is no route that changes a role yet, and the
  admin audit log is RP.3.1's. Sign-in, lockout and resets are logged by account id only.
- **No events.** Identity publishes nothing; `AccountRegistered` arrives with its first subscriber (RP.5.1), and
  `AccountDeletionRequested` with RP.0.8.
- **Email is best-effort** (PC-33) until Notifications: a message queued when the process stops is lost.
- **In Development the key rings are readable** (PC-38); a deployment must supply the certificate, and refuses to
  start without one.
- **A password change ends other sessions within five minutes**, not at once: the revalidation interval.
- **There is no signed-in shell yet**, so the account pages carry their own frame and the start page stands in.
