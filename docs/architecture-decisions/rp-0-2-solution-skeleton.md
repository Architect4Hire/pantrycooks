# RP.0.2 Solution Skeleton Decisions

Decisions taken while building the solution skeleton (RP.0.2, NF-01 and NF-04). They extend
[`baseline.md`](baseline.md) and continue its numbering. Each is an implementation decision, not a product one:
where the owner chose, it says so; where the record is an inference or a constraint discovered in the tooling,
it says that instead.

Date: 2026-12-01.

| ID | Decision | Status |
| --- | --- | --- |
| PC-15 | Aspire 17.0 and its path-based project model | Decided |
| PC-16 | `src/WebHost/PantryCooks.Web` and no `src/Ssr` directory | Decided by the owner |
| PC-17 | One Angular application, two builds, two route tables | Decided |
| PC-18 | A Service Bus topic is declared with its first subscription | Forced by the emulator |

## PC-15 Aspire 17.0 and its path-based project model

The AppHost, its hosting integrations and `Aspire.Hosting.Testing` are pinned to **17.0.0**, the stable release
matching the Aspire CLI installed on this machine (17.0.0); `net10.0` stays the target framework, which Aspire
17 supports.

Aspire 17 changes two things this repository would otherwise have copied from CreatorPantry (Aspire 13.6.4) and
from the `add-aspire-resource` skill's examples:

- **`Aspire.AppHost.Sdk` is obsolete.** The AppHost is a plain `Microsoft.NET.Sdk` executable referencing
  `Aspire.Hosting.AppHost` and `Aspire.Hosting.Dotnet`.
- **`AddProject<Projects.X>("name")` is obsolete in favour of `AddDotnetProject("name", "<path>.csproj")`.**
  With `TreatWarningsAsErrors` the old call would not build, so this is not a preference.

`global.json` pins the **SDK** to `11.0.100` with `rollForward: latestFeature`, because that is the SDK
installed here and the one CI installs; the .NET 10 of `CLAUDE.md`'s stack is the target framework and the
runtime, which `Directory.Build.props` states once for every project.

**Consequences:** the AppHost has **no** `ProjectReference` to any host or service, so the application model can
compose eleven services without every one of them becoming a build dependency of the AppHost — a better fit for
`.claude/rules/services.md` than the generic API was. In exchange, a project path is a string the compiler does
not check, so `ApplicationModelTests.Every_project_the_app_host_names_exists` reads the path off every project
resource in the built model and fails when one does not exist on disk. `aspire run --watch` is not yet
implemented for this resource model; nothing here depends on it.

**Cost:** the AppHost examples in `.claude/skills/add-aspire-resource/SKILL.md` and
`.claude/skills/aspireify/references/apphost-wiring.md` are 13.x-shaped. They are left as they are — the skill
already says to confirm each API against the installed Aspire version, and this record is what says which
version that is.

## PC-16 `src/WebHost/PantryCooks.Web` and no `src/Ssr` directory

`CLAUDE.md` and `readme.md` lay out `src/Web/PantryCooks.Web/` (the .NET host for the signed-in bundle)
alongside `src/web/` (the Angular workspace). **On a case-insensitive filesystem those are one directory**, and
on a case-sensitive CI runner they are two, so the same solution would resolve differently on a developer's Mac
and in the pipeline. One of the two names had to change.

The owner chose, on 2026-12-01: the Angular workspace keeps `src/web/`, which `CLAUDE.md`, `readme.md`, two rule
files and four skills cite by path, and the .NET host moves to **`src/WebHost/PantryCooks.Web/`**.

There is **no `src/Ssr/` directory**. Angular 22's server-side rendering output is a Node server
(`dist/pantry-cooks/server/server.mjs`); `PantryCooks.Ssr` is therefore the Aspire resource `ssr`, a Node
application run from the Angular workspace, not a .NET project. The owner chose this shape over a placeholder
.NET host or a second npm root.

**Consequences:** `CLAUDE.md` and `readme.md` still show `src/Web/` and `src/Ssr/`. Their layout blocks are the
owner's documents; this record is the correction, and the prompt that next revises them should apply it.

## PC-17 One Angular application, two builds, two route tables

`src/web/` holds one Angular application serving both halves of the site, built twice:

| Target | Base href | Output | Host | Routes |
| --- | --- | --- | --- | --- |
| `build` | `/` | `dist/pantry-cooks/{browser,server}` | `ssr` (Node) | `src/app/app.routes.ts` |
| `build-app` | `/app/` | `dist/pantry-cooks-app/browser` | `web` (.NET) | `src/app/app.routes.app.ts` |

The second route table is swapped in by the `build-app` target's `fileReplacements`. Two builds rather than one
because the halves are served under different base hrefs by different hosts, and a single route table cannot be
rooted at both `/` and `/app/`. One application rather than two because `.claude/rules/frontend.md` puts
`src/app/public/` and `src/app/features/` in one application's source tree, and both halves share the design
system, models and API services.

**Consequences:** `npm run build` builds the app bundle and then the SSR server, which is what `CLAUDE.md`'s
"library, app and SSR" describes; RP.0.4 prepends the library build. A component used by both halves is built
into both bundles.

## PC-18 A Service Bus topic is declared with its first subscription

`.claude/rules/aspire.md` asks for every topic, subscription, filter and queue in
`.claude/rules/messaging.md` to be declared in the AppHost. The eleven event topics **cannot** all be declared
yet: the Service Bus emulator validates its generated configuration at startup and **refuses a topic that has no
subscription**, exiting before the namespace exists, which leaves every resource waiting on `messaging` waiting
for ever. This was observed, not assumed — the emulator's startup trace fails asserting a topic's subscription
collection is not empty.

So each topic is declared by the prompt that first gives it a subscriber, beside that subscription. The four
command queues are declared now, because a queue needs nothing else. `.claude/rules/messaging.md` remains the
authoritative catalog of topics and their owners; the AppHost keeps no second copy of it.

Whichever side arrives first declares the topic: a consumer brings its own subscription, and a **publisher**
with no consumer yet has to bring one too, because its outbox dispatcher cannot publish to a topic that does not
exist. In practice that is the question worth asking at the time — an event with no consumer is either premature
or a consumer somebody forgot — and the prompt that publishes it answers it rather than discovering a dispatcher
dead-lettering every message.

**Consequences:** `.claude/rules/aspire.md`'s Service Bus bullet is amended in the same change to state the
constraint. `ApplicationModelTests` holds the emulator's rule — a topic declared without a subscription fails a
test rather than an `aspire run` — so no later prompt rediscovers this the hard way.
