# RP.1.14 Search Performance Budget Decisions

Decisions taken while building the search load test and holding search to its budget (RP.1.14, NF-03: "search
answers in under 300 ms at p95"). They continue the numbering of [`rp-1-13-search.md`](rp-1-13-search.md). The owner
approved the load profile before implementation, and chose on three questions: the latency is measured at Search's
HTTP API (PC-184), the gate is held at 20 requests a second (PC-185), and the test runs weekly and by hand (PC-186).

Date: 2026-12-12.

| ID | Decision | Status |
| --- | --- | --- |
| PC-184 | The budget is measured at Search's real HTTP API, hosted in the test, against a real engine holding 1M synthetic recipes | Decided by the owner |
| PC-185 | Fixed-rate load: the gate is every request sent, p95 < 300 ms, errors < 0.1% and results where expected, at 20 a second for five minutes on 1M recipes; 50 a second is reported | Decided by the owner |
| PC-186 | The test runs weekly and by hand in its own workflow, never on a push or a pull request | Decided by the owner |
| PC-187 | The synthetic library and the query mix are fixed by seed and built with Search's own code | Decided |
| PC-188 | No tuning: the budget holds with Search's settings as RP.1.13 shipped them | Decided |

```text
src/Services/Search/PantryCooks.Search.Load    console, not *.Tests: the ordinary CI run builds and format-checks it,
                                               and never runs it
  SyntheticCorpus   library v2: 1M recipes from seed 1314 (SplitMix64 per recipe), starter-words.json, SearchDocuments.Build
  SyntheticIndex    built fresh by default (a throwaway engine only); --reuse is asked for, never assumed; 100-min ceiling
  SearchApiHost     Search's Api in-process (WebApplicationFactory), its real Meilisearch gateway
  QueryMix          the approved mix, drawn on the scheduling loop, by seed per stage
  LoadRun           open model, fixed rate, timed from when each request was due; nearest-rank p50/p95/p99
  report            search-load.json, search-load.md, the job summary; exit 1 when the gate fails or the run does not finish
.github/workflows/search-load.yml   Sundays 03:00 UTC + workflow_dispatch (no inputs); engine on 127.0.0.1 with a
                                    masked random key; 150-minute timeout
```

## PC-184 Where the budget is measured

**Decision.** Search's real Api runs in the test's own process (`WebApplicationFactory`, ASP.NET Core's in-memory
server), its index gateway talking to a real Meilisearch that holds the library. Every request runs the production
pipeline: routing, the controller, the facade, the business rules, the gateway and the engine. The test's HTTP client
times each request from send to the last byte of the answer.

**What is not in it.** The YARP gateway's hop, its public-read rate limit, the network between gateway, Search and
the engine, and validating a token (the route is anonymous, and none is sent). Search's database and Service Bus are
never called by a search, so the test gives them addresses that go nowhere, and it removes the backfill and every
building-block background service — the outbox, the consumers, the analytics writer, and the internal-route guard, which
a public route does not pass through.

**Why not the whole AppHost.** SQL Server, the Service Bus emulator, Redis, the gateway and a million-recipe engine on
one 16 GB runner would be measuring the runner. The owner chose the Api.

## PC-185 The load

**Decision.** An open model: requests are due on a fixed schedule whether or not earlier ones have answered, and each
is timed from when it was **due**, not from when it was sent, so a sender that falls behind shows as latency rather than
hiding it (no coordinated omission); the largest lag is reported. Each query is drawn on the scheduling loop, in order,
so a stage's sequence is the same every run.

The gate fails unless, on the steady stage:

- every one of the 6,000 requests was sent;
- p95 < 300 ms (over successful requests; p95 over every attempt is reported beside it);
- under 0.1% failed;
- under 1% of the searches that should find recipes found none, and no search for words no recipe has found one — a
  search that answers fast with nothing has not met its budget;
- and the run is the budget's: 1,000,000 recipes with a five-minute steady stage. A smaller run says in its report that
  it is not the budget.

| Stage | Rate | Length | Judged |
| --- | --- | --- | --- |
| warm-up | 20/s | 30 s | no, and not reported |
| **steady** | **20/s** | **5 min** | **p95 < 300 ms, errors < 0.1%** |
| headroom | 50/s | 1 min | reported |
| engine-processing | 20/s | 1 min | reported: the engine's own `processingTimeMs`, sent straight to it |

The query mix, 24 results a page: 40% one common word, 20% two, 10% a typo, 10% a synonym, 8% three to five words, 5%
nothing matches, 4% no words at all, 3% a deep page (results 240–960); 80% best match, 10% quickest, 10% newest. The
report breaks the steady stage down by kind.

**Why 20.** The owner's choice: a modest MVP launch. 50 a second is reported as headroom.

## PC-186 When it runs

**Decision.** `.github/workflows/search-load.yml`: Sundays at 03:00 UTC, and by hand, exactly as the schedule runs it:
the size and the rate are the budget's and are not inputs. It starts the engine image the AppHost pins
(`ApplicationModelTests` holds the two equal) on 127.0.0.1 only, with a key made in the job and masked, and its indexing
memory capped at 6 GiB so it cannot starve the harness; it records the runner's cores, memory and load, builds and runs
the harness, writes the report to the job summary and an artifact, and fails when the gate fails. The ordinary CI run
finds `*.Tests` projects only, so it never runs this, but it does build and format-check it.

A change to the index's settings, its documents or its synonyms is run against this by hand before it is merged (the
workflow's manual run, or the harness on a local engine), with the relevance fixtures.

**What the runner is.** GitHub's standard Linux runner for a public repository: 4 cores and 16 GB. It is slower than a
production engine, so a pass there is a conservative pass.

## PC-187 The library and the mix are fixed

**Decision.** Library version 2: a million recipes from seed 1314, each from its own generator seeded by SplitMix64 of
the seed and its number, so the library is the same in every process. (Version 1 seeded from `HashCode.Combine`, which
.NET seeds afresh in every process; its figures came from a library no other run would build, and are discarded.) Each is built with Search's own `SearchDocuments.Build` from the copy
shape the Worker reads, and the index is created, configured and given its synonyms by Search's own gateway, so the
library is shaped exactly as production's is. Each recipe has a 3–7 word title, 6–18 ingredient lines drawing on
Catalog's 351 starter ingredients (copied into `starter-words.json`, so neither a change to Catalog's starter nor its
folder layout changes or breaks the library) (onion and garlic often, saffron rarely, as real recipes do), 0–4 tags, a summary on
60%, a picture on 70%, a source mix of 70% community, 25% editorial, 4% PantryPress and 1% CreatorPantry, and a total
time of 5–480 minutes, missing on 10%. The synonyms are the starter words, by the production rule (PC-180).

The library is built fresh by default, which deletes the engine's `recipes` index: the harness refuses an engine not
on this machine unless `--disposable-engine` vouches for it. `--reuse` keeps a library already built, and applies the
settings and the synonyms again; it is never assumed from a document count.

## PC-188 Tuning

**Decision.** None was needed: on a million recipes the steady stage holds the budget with Search's settings as
RP.1.13 shipped them (the figures are below). The candidates, kept for the day a run fails, are a search cut-off
(`searchCutoffMs`), proximity by attribute rather than by word (`proximityPrecision`), and a search-only key for the Api.
A change to the index's settings runs this test and the relevance fixtures before it is merged.

## Review

`@architecture-reviewer` raised three blockers, thirteen warnings and six suggestions, and confirmed the percentile
arithmetic, the cursors, the error counting, the triggers and the boundaries.

- **Fixed, the three blockers:** a run on an empty or small library could pass (the gate now requires 1,000,000 recipes
  for the budget, every request sent, and results where they are expected); the query mix was drawn from one generator
  on many threads (it is drawn on the scheduling loop now); and the library was not the same from run to run (PC-187).
- **Fixed, warnings:** timing from when a request was due, with the sender's lag reported; p95 over every attempt
  reported; the gated size and rate no longer inputs; a stage that sent fewer requests fails; a library is built only on
  a throwaway engine and reused only when asked; the engine bound to 127.0.0.1 with a masked random key; the image named
  in full in the AppHost and held equal to the workflow's by a test; the rule's wording; Catalog's starter copied into a
  fixture rather than read from Catalog's folders; the `Load` project in the service layout; indexing bounded within the
  job, with a report when a run does not finish; the runner's cores, memory and load recorded, and the engine's indexing
  memory capped; the engine stage asking the engine the gateway's way; a malformed engine address refused plainly.
- **Recorded:** the figures below are from a run on this machine whose report is kept beside this record
  (`rp-1-14-search-budget/search-load-local.json`); pinning the workflow's actions by commit, which `ci.yml` does not do
  either, is left to a change that does both.

The first run with these checks failed, and was right to: 122 of 607 typo searches found nothing. The harness had
dropped a letter from five-letter words, and the engine forgives no typo in a word of four letters or fewer — "onon" is
not "onion" to it, or to a reader. The typo searches are now made from words of six letters or more, so what is typed is
five or more, which the engine forgives one typo in. That rule is the engine's, and RP.1.13's relevance fixtures already
held it to the cases a cook types.

## Verification

The full test on this machine (16 logical processors, Windows 11, Docker Desktop with 16 GB), 2026-12-12, library v2:
a million recipes indexed in 1.1 minutes (3.3 GB of raw documents), then the default stages on that library
(`--reuse`). Its report is [`search-load-local.json`](rp-1-14-search-budget/search-load-local.json). **The budget held:
p95 26.2 ms against 300, every request sent, no errors.**

| Stage | Rate | Requests | Errors | Found nothing | p50 ms | p95 ms | p99 ms | max ms | max send lag ms |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| **steady** | 20/s | 6,000 of 6,000 | 0 | 14 | 14.2 | **26.2** | 39.1 | 214.4 | 21.8 |
| headroom | 50/s | 3,000 of 3,000 | 0 | 7 | 13.1 | 22.4 | 30.7 | 54.3 | 16.0 |
| engine-processing | 20/s | 1,200 of 1,200 | 0 | 4 | 3.0 | 15.0 | 35.0 | 136.0 | 228.8 |

| Kind (steady) | Requests | Found nothing | p50 ms | p95 ms |
| --- | ---: | ---: | ---: | ---: |
| one word | 2,389 | 0 | 12.8 | 20.5 |
| two words | 1,207 | 0 | 16.9 | 28.1 |
| typo | 604 | 14 | 11.0 | 18.2 |
| synonym | 590 | 0 | 14.9 | 24.9 |
| several words | 475 | 0 | 18.6 | 30.2 |
| no match | 311 | 311, as it should | 8.7 | 15.7 |
| browse | 246 | 0 | 10.0 | 17.0 |
| deep page | 178 | 0 | 27.7 | 65.5 |

How to read it:

- **The times are from when each request was due.** On Windows that includes the timer's own lateness, which is why
  the median is about 14 ms through the Api against 3 ms in the engine. It is the conservative measure.
- **A deep page is the costliest search**, which is one reason paging stops at 1,000 (PC-183).
- **14 typo searches (2.3% of typos, 0.2% of all searches) still found nothing**, under the gate's 1%. They are words
  whose dropped letter the engine does not forgive; the relevance fixtures hold the cases a cook types.
- **Two earlier runs are discarded:** library v1's (its library could not be built again, PC-187), and the first v2 run,
  which failed on the typo searches the Review describes.

After the run, the library was checked by hand: a million documents, with "chicken", "chiken" and "courgette" each
matching ("courgette" through its synonym, zucchini) in 2–4 ms of engine time, and "xylophone stew" matching nothing.

## Known gaps

- **The gateway hop and the network are not measured** (PC-184).
- **The scheduled job has not run yet**, so there is no figure from GitHub's 4-core runner: it runs on its first Sunday
  after the change is merged, or by hand. The figures above are from a 16-core machine, so that first run is the
  runner's calibration, and the record says whether a runner pass is the conservative one PC-186 expects.
- **One engine, no replicas**: the Community Edition has none (PC-176); a production engine's figures depend on its
  size.
