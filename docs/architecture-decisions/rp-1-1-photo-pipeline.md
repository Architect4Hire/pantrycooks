# RP.1.1 Photo Pipeline Decisions

Decisions taken while creating the Media service and its photo pipeline (RP.1.1, NF-10). They continue the numbering
of [`rp-0-11-analytics.md`](rp-0-11-analytics.md). Where the owner chose, the record says so. The owner approved the
stages and the limits shown before implementation, and chose on the two questions the design could not settle: that
Media joins PC-53's deletion choreography now rather than later, and that a real malware scanner runs in the
application model by default.

Date: 2026-12-03.

| ID | Decision | Status |
| --- | --- | --- |
| PC-84 | Media is a service with a Worker: the Api takes uploads, the Worker renders them | Decided |
| PC-85 | Every picture is walked end to end, and the whole file is accounted for | Decided |
| PC-86 | ClamAV in the application model, on by default; unscanned means unstored | Decided by the owner |
| PC-87 | Magick.NET is the decoder, because AVIF has no other | Decided |
| PC-88 | An asset is published content with an author, not an account-owned row | Decided |
| PC-89 | The row before the bytes, and the command after them | Decided |
| PC-90 | Renditions are served by Media, and an original never is | Decided |
| PC-91 | Orientation is applied before metadata is stripped | Decided |
| PC-92 | PC-53 is built now, with Media as its first participant | Decided by the owner |
| PC-93 | No `MediaReady` yet: the event arrives with Recipes | Decided; `MediaReady` arrived in RP.1.2 (PC-100) |
| PC-94 | A raised body limit is one number in three places, held together by a test | Decided |
| PC-95 | An erasure tombstones the account first, and sweeps until nothing is left | Decided (from the review) |
| PC-96 | One frame only: an animation is refused at inspection | Decided (from the review) |

## PC-84 Media is a service with a Worker: the Api takes uploads, the Worker renders them

The Media service (schema `media`) is created with the add-service skill: `PantryCooks.Media.Api`, `.Domain`,
`.Contracts`, `.Tests` and — the first in PantryCooks — a `.Worker`. The catalog already names Media as one of the
four services that get one (`.claude/rules/services.md`), and the split falls where the work does:

- **The Api** takes an upload and answers the person: the bounded read, the inspection, the limits, the scan, the
  original's bytes and the rows. All of it is bounded work on a request thread, and a refusal is something to tell
  the person about.
- **The Worker** strips the metadata and writes the renditions: five widths in three formats is seconds of CPU per
  picture, and a decoder that falls over should take no request with it.

Between them is `Media.ProcessAsset.v1` on `media-requests`, the queue `.claude/rules/messaging.md` already named.
The command is written to Media's outbox, so the work survives the request that asked for it, and a command is the
right shape even though sender and receiver are the same service: it is work exactly one host must do once.

`AddPantryWorker` in the AppHost gives a worker the same database, Service Bus and **the same credential** as its
Api — it is the same service asking, and a second identity for one service would be a second thing to grant and
revoke — and no endpoint at all, because it answers no request.

## PC-85 Every picture is walked end to end, and the whole file is accounted for

`Managers/FileInspection/ImageFileInspector` is the one reader of every picture that enters PantryCooks
(`.claude/rules/media.md`). PNG, JPEG, WebP and GIF are walked from their signature to their last byte: every chunk
length, every marker and every block must land where the format says, and the file must end where the picture does.

Sniffing eight bytes is what a polyglot relies on. A file that decodes as a picture and also holds an archive, a
script or a video is two files pretending to be one, and the reader that disagrees with ours downstream is the one
that matters. So:

- **Trailing bytes are refused** in every format. The two exceptions are harmless padding (`0x00`/`0xFF` after a
  JPEG's last EOI, a RIFF pad byte) and the one real allowance below.
- **A JPEG may be followed by complete JPEGs.** A gain map, a depth map and a multi-picture file are written that way
  by ordinary phone cameras, and refusing them would refuse photographs. The first picture's dimensions are the
  asset's.
- **A motion photo's video tail is refused**: an MP4 box is not a JPEG, so the rule above excludes it.
- **A ZIP end-of-central-directory record reachable from the last 64 KiB is refused**, independently of the walk.
  That is where an archive tool looks, so an archive hidden in a JPEG comment segment — which the walk accepts, as
  it must — is still refused. Both checks are needed, and each catches what the other does not; both are tested.
- **A declared content type that names an accepted format and disagrees with the bytes is refused.** The two
  disagreeing is itself the problem, whichever is right. A type Media does not accept at all is ignored, because
  browsers send odd ones.
- **Every length is compared in `long`.** A chunk length near `int.MaxValue` wraps negative in `int` arithmetic,
  passes a bounds check and then throws while slicing — a 500 where the caller is owed a refusal. The review found
  this in the PNG walk; there is now a test that puts such a length mid-file.

Nothing decodes pixels, so a malformed file costs no memory and no time beyond its own length, and the
decompression-bomb limits are applied to the dimensions the header states before any decoder sees the bytes.

Bytes arrive through `BoundedCopy` (`BuildingBlocks/Io`), never `CopyToAsync`: a declared `Content-Length` is a claim,
and a sender decides when to stop. One byte over the limit and the read is abandoned with nothing kept — a part of a
file is not a smaller file, and a caller told its upload succeeded on truncated bytes would be lied to. It is in
BuildingBlocks because URL import (BR-05) and receipt scanning (PN-07) read untrusted bytes too.

## PC-86 ClamAV in the application model, on by default; unscanned means unstored

**The owner's decision.** Nothing is public before its scan, so the scan is not optional, and a pipeline that quietly
skipped it when no engine was configured would make the rule a comment.

`clamav/clamav:1.5.5-debian13-slim` is a required resource in the AppHost. ClamAV's own documentation says the
versioned tag is "a release preloaded with signature databases" and that `<version>_base` is "a release with no
signature databases" ([Docker](https://docs.clamav.net/manual/Installing/Docker.html)), so a clean clone needs no
signature download; clamd still takes half a minute or so to load the database into memory. The same page gives 3310
as the port the official image listens on. There is no health check, because clamd speaks its own protocol rather
than HTTP — and the honest report of a scanner that is not ready is what the pipeline already does with one that is
unreachable.

`IMalwareScanGateway` is the application's own boundary, with two adapters:

- `ClamAvScanGateway` speaks `zINSTREAM`, as the [clamd protocol
  guide](https://docs.clamav.net/manual/Usage/ClamdProtocol.html) sets it out: the `z`-framed command terminated by
  NUL, the file in chunks each with "a 4-byte unsigned length in network byte order", a zero-length chunk to end the
  stream, and a reply terminated by NUL — `stream: OK` or `stream: <signature> FOUND`. A stream rather than a path,
  because the file is never written anywhere a scanner could read it until the scan has passed. **Every failure is
  `Unavailable`, never clean**: a refused connection, a timeout, a half-loaded database, and an answer that is
  neither verdict — including the `INSTREAM size limit exceeded` a stream over clamd's `StreamMaxLength` gets — all
  mean nobody looked. The engine's own words are logged and never returned.
- `UnavailableMalwareScanGateway` is registered when no endpoint is configured, and refuses every upload with
  `media.upload.scan_unavailable.unavailable`. A developer who turns the container off gets a pipeline that says so.

`Media:MaxUploadBytes` is **20 MiB**, deliberately well under any ordinary `StreamMaxLength` in `clamd.conf` (whose
default the documentation does not state). A stream over clamd's limit is answered with `INSTREAM size limit
exceeded`, which this gateway treats as unscanned and so refuses — so the application's limit is deliberately the
tighter of the two, and the two cannot disagree about a file.

clamd **authenticates nothing**: its own documentation says it "will accept commands from any source that can reach
that socket" and "Do not expose a TCP socket to untrusted networks"
([Scanning](https://docs.clamav.net/manual/Usage/Scanning.html), ClamdProtocol), and `SHUTDOWN` is reachable when
`EnableShutdownCommand` is set. Locally the endpoint is one Aspire binds for this machine's own hosts; a deployment
keeps it on the internal network and never publishes it. The AppHost says so beside the resource.

The end-to-end journey proves the scan is real with **EICAR**, the string every engine is required to report — the
only honest way to test a scanner without putting malware in a repository.

## PC-87 Magick.NET is the decoder, because AVIF has no other

`Magick.NET-Q8-AnyCPU` (Apache-2.0), verified on this machine to read and write AVIF, WebP and JPEG. The rules ask for
responsive renditions in AVIF, WebP and JPEG; ImageSharp writes no AVIF, and its split licence is not free for a
commercial consumer platform. SkiaSharp writes no AVIF either. Q8 is eight bits a channel, which is what every
rendition format stores.

`Managers/Rendering/MagickImageRenderer` does no I/O: it is handed bytes and gives bytes back, so the worker owns when
the work happens and the renderer owns what it produces. One decode produces the oriented dimensions, the metadata
findings and every rendition, because decoding is the expensive part.

## PC-88 An asset is published content with an author, not an account-owned row

`MediaAsset` carries `OwnerAccountId` and has **no global query filter**. A ready rendition is what an anonymous
visitor's recipe page is served, so a filter that returned nothing without a session would hide every picture from
every public read. In `.claude/rules/tenancy.md`'s terms it is published content with an author key, as a recipe or a
review is — not account-owned data.

What stands in for the filter is that every read goes through `MediaRepository`, and there are exactly **two shapes**
of read:

- one that names an owner and returns only that owner's rows, in any state;
- one that names nobody and returns only what is `ready`.

There is deliberately no read that takes "the owner, if any", because that is the shape that leaks. The facade picks
between the two, and `IsolationTests` holds the pair to two accounts: a stranger reading an upload that is not ready,
a rejected asset, or a rendition of either, gets the same answer as for a picture that never existed.

Editorial ownership — an asset a publication holds rather than a person — arrives with Editorial (RP.4.1) as a column
added then.

## PC-89 The row before the bytes, and the command after them

The order in `MediaDataLayer.StoreUploadAsync` is **scan, row, bytes, command**, each step durable before the next,
and the order is a privacy decision rather than a convenience:

- **The scan is first** because nothing unscanned is written. `.claude/rules/media.md` puts it in the DataLayer, and
  that is where the gateway is called from.
- **The row is before the bytes** so that every object in storage has a row that names it. An object written before
  its row would survive its account's deletion, because the erasure finds bytes through the rows — the one ordering
  that leaves a picture nobody can erase.
- **The command is last, in its own save**, so the dispatcher can only see work whose bytes are already there.

Each window is then recoverable rather than silent. An upload interrupted after its row and before its bytes is taken
back outright (`EraseAssetAsync`), because an asset whose original is missing is nothing anyone could be shown. One
interrupted after its bytes and before its command leaves an asset its owner sees as still working, and **a second
upload of the same file picks it up again**: the checksum match finds the version, and if its rendering was never
asked for, this asks again. That also makes a retried upload free rather than a second copy of the photograph.

The checksum is matched **within an account**. Two accounts uploading one photograph each own their own copy, and
neither learns that the other has it.

Renditions are written bytes-first, which is safe for the opposite reason: a rendition's key is under its asset's own
prefix, so an erasure reaches it whether or not its row was written.

## PC-90 Renditions are served by Media, and an original never is

`GET /api/v1/media/renditions/{id}` streams a rendition from private storage. It is the only way any picture leaves
Media. No storage credential, container URL or signed link is ever handed out, and the containers are created with
`PublicAccessType.None` stated outright rather than left to the provider's default.

The response is `public, max-age=…, immutable` with the rendition's id as its entity tag, because a rendition's bytes
never change — a new picture is a new rendition with a new id. That is what lets a CDN in front of Media keep it.
The read requires the asset to be `ready`, so a rendition of a rejected or still-processing asset is not servable
even to someone who knows its id, and not to its owner either.

An asset answers with one source per format in AVIF, WebP, JPEG order, each with the `srcset` attribute value a page
writes verbatim — the URLs and their width descriptors, narrowest first. The widths and heights are the server's, so
the browser reserves the space and does no arithmetic (`.claude/rules/frontend.md`).

Object keys come from `Managers/Storage/ObjectKeyGrammar` and nowhere else, built from server identifiers only. The
store **refuses a key the grammar did not produce**, which is what makes "keys are built from server identifiers"
enforceable rather than a convention: traversal, a leading slash, an uploaded file's name and an overlong name are not
things to sanitise but things the store cannot be asked for. `ObjectStoreBoundaryTests` reads the source and fails a
class other than the module's `*ObjectGateway` that takes `IPrivateObjectStore`, a container name outside the
grammar, and a key built by interpolation.

## PC-91 Orientation is applied before metadata is stripped

An EXIF orientation tag is metadata. Stripping it without first rotating the pixels would publish every phone
photograph on its side, so the renderer calls `AutoOrient()` first, then converts a wide-gamut picture to sRGB (a
colour profile is stripped too, and removing it without converting shifts the colours), then strips everything.

The dimensions a page lays out against are therefore the **oriented** ones, which the worker writes back onto the
version: the numbers the inspector read from the raw header may have been the other way round. A test takes a
landscape JPEG with an orientation tag and asserts every rendition comes out portrait.

Nothing is ever scaled up. A width above the original's would invent detail the photographer did not take, so the
widths are the configured ones the original can fill, plus the original's own width when it is narrower than the
widest configured size — a 1:1 rendition always exists. A transparent PNG's JPEG rendition is flattened onto white,
not onto the black a dropped alpha channel leaves.

`MediaAssetVersion.ContainsLocationMetadata` records that the original held a GPS position. It is a fact about the
file worth knowing and it is **never published**: the original is never served, and a rendition carries no profile at
all, which a test asserts for every rendition of a picture that had one.

## PC-92 PC-53 is built now, with Media as its first participant

**The owner's decision.** Media holds account data — the pictures an account uploaded — and `.claude/rules/tenancy.md`
says a service that does joins the deletion workflow in the same change. PC-53 anticipated Recipes (RP.1.19) or
Household (RP.5.1) as the first joiner; Media got there first, so PC-53 moves from proposed to built, as its design
set out:

- Identity's erasure writes `Identity.AccountDeletionRequested.v1` (the opaque account id and an instant, and nothing
  of the person) to its outbox **in the erasure's own transaction**, and leaves `AccountDeletions.CompletedAt` null.
  Identity still erases its own rows at once: the person's sign-in and address are gone the moment they ask. What
  waits is the record that everybody is done, not the erasure.
- Media's handler deletes every asset, version and rendition row of the account and **the bytes before the rows** —
  a row deleted first would leave bytes nothing names — then publishes `Media.AccountDataErased.v1` in the same save.
  An account with no pictures still answers: Identity is owed a reply from every participant, and "nothing to erase"
  is a complete answer.
- Identity records each answer in `AccountDeletionAcknowledgements` (the opaque id, a service's name, an instant) and
  sets `CompletedAt` when every service in `AccountDeletionParticipants.All` has answered.

Two things are named **in code rather than configuration**. The participant list, because a deployment that could
shorten it could mark a deletion complete while a service still held the person's data; and which service an answer
speaks for, because a message cannot vouch for which service sent it any more than it can for which account it is
about. An answer from a service the deletion does not wait for is refused.

This is also what gives `identity-events` and `media-events` their first subscribers, so both topics become
declarable (PC-18) in one change — neither is a topic with nothing to read it.

`TransportDataErasure` already deleted only **sent** messages about an account and left unsent ones; that is now load
bearing rather than incidental, because the unsent message it leaves is the erasure event itself. PC-53's note about
deleting the account's other unsent messages needs no code: Identity publishes nothing else.

**The export is not joined.** How a second service's part reaches Identity's archive — a blob referenced by event, or
a synchronous read at download — stays PC-53's open question, and `MediaAccountData` says so table by table. Deletion
does not wait for that answer, because an account that asks to be forgotten is not owed an archive first.

## PC-95 An erasure tombstones the account first, and sweeps until nothing is left

**From the review**, which found that the erasure as first built could answer while pictures remained. A session
outlives a deletion until the gateway revalidates it, and the scan alone may take thirty seconds: an upload could be
authorised before the deletion and commit after the sweep. Its row would survive, nothing would ever list it again,
and Identity would already have been told Media had finished.

So `media.MediaAccountErasures` is Media's own tombstone — the opaque account id and an instant, written and
committed **before** anything is deleted and never removed. Every path that would write something of that account's
reads it: the upload, after the scan and as late as possible before the row; and the render, at the claim, before any
rendition is encoded. An account id is never reused, so a tombstone cannot wrongly refuse a later account.

A tombstone alone is not enough, because a request that passed its own check a moment earlier can still commit while
the first sweep runs. So the erasure **sweeps again, and keeps sweeping while it finds anything**: each pass lists the
account's assets, deletes their bytes, and then deletes exactly those rows — not every row the account has, which
would delete one that arrived mid-pass and leave its bytes with nothing to name them. The loop is bounded at three
passes, because every pass refuses more and creates nothing, and a third that still finds rows is logged as the
defect it would be. Media answers only after the sweep, so Identity cannot complete a deletion while a picture is on
its way.

The same ordering fixes a smaller case the review also found: an upload whose bytes failed to store now has its
prefix swept before its row is removed. A write that reached storage and lost its answer leaves an object, and once
the row is gone nothing names it — so the bytes go first, and if the sweep itself fails the row is kept, which leaves
the asset named, erasable, and rejected by the worker as `original-missing`.

## PC-96 One frame only: an animation is refused at inspection

**From the review.** The walk accepted any number of GIF image descriptors and any WebP `ANMF` chunk, and the pixel
limit only ever saw the header's canvas — so an animation passed inspection and the decoder then read every frame
unbounded.

A rendition is one picture, so publishing an animation's first frame is not publishing what was uploaded. Both walks
now refuse a second frame with `animated`, which also closes the unbounded-decode path, and the renderer sets
ImageMagick's own `ResourceLimits` (width, height, and memory at four bytes per pixel of the pixel ceiling) so a file
whose header understates its cost is stopped inside the decoder rather than discovered when the worker runs out of
memory. A resource limit reached while decoding is a `MagickException`, which the pipeline already treats as the
file's problem rather than something to retry. The worker also runs two renders at once rather than the consumer
host's default eight, because a decode at the ceiling is hundreds of megabytes.

Video is still ED-03's, and an animated recipe photo is a decision for the prompt that wants one.

## PC-93 No `MediaReady` yet: the event arrives with Recipes

Media publishes exactly one event today, its erasure answer. `MediaReady` and `MediaRejected` are what Recipes,
Community and Editorial will hold media ids and rendition URLs from, and they arrive with their first subscriber,
Recipes (RP.1.2). A topic is declared with a subscription (PC-18), and an event nobody reads is dead code that would
be filtered out of the one subscription that exists and dropped.

Until then an asset is read through `GET /api/v1/media/assets/{id}`, which is what the uploading page polls while the
worker finishes.

**Answered in RP.1.2** (`rp-1-2-recipe-core.md`, PC-100): Recipes subscribes on `media-events`, so `MediaReady` is
published now and carries the facts a page writes its `<picture>` from. `MediaRejected` still has no subscriber and
is still not published — a projection row is only ever made for a picture that became ready, so a "rejected" row
would say nothing, and the uploader's own page learns of a refusal by reading the asset.

## PC-94 A raised body limit is one number in three places, held together by a test

Three numbers have to agree: `Media:MaxUploadBytes`, the action's `[RequestSizeLimit]`, and the gateway route's.

The gateway's endpoints are YARP configuration and carry no `[RequestSizeLimit]`, so `RouteBodyLimits` reads a
`MaxRequestBodyBytes` value off the matched route's metadata and `EdgeHardening.UseRequestBodyLimit` takes a
per-route resolver for it. `UploadRouteLimitDriftTests` fails when the three disagree, and the reason is in the test:
the gateway refusing below the action's limit would refuse every real upload at the edge, the gateway accepting above
it would carry twenty megabytes across the network to be refused at the far end, and either differing from
`Media:MaxUploadBytes` would make the limit a person is told about not the limit that applies. A second platform test
fails a route that raises the limit without being the upload route.

## What the journey caught that no unit test could

The first real `aspire run` of this service failed to start it: `MediaStorageInitializer` is a hosted service, so a
singleton, and it took the scoped `IMediaObjectGateway`. The container refuses that, and it refused it before the Api
served a request.

Nothing in 138 passing tests saw it, for two compounding reasons, and both are now fixed:

- the Api test factory **removed** the hosted service, so the registration was never in the graph the container
  validated;
- the factory and the domain test host replaced the scoped `IPrivateObjectStore` and `IMalwareScanGateway` with
  **singletons**, so even a hosted service that did hold one would have validated.

A fake now replaces its provider at the lifetime the real registration uses — the store and the scanner scoped, the
container initializer a singleton — and the hosted service stays registered with a no-op initializer. Reintroducing
the original mistake on purpose now fails `MediaApiTests` with the same message the dashboard showed, which is what
makes this a test rather than a note. The initializer itself takes the singleton initializer, because creating
containers needs no request and so nothing a scope is for.

The lesson generalises past Media: **a test double registered at a different lifetime from the thing it replaces
takes the lifetime graph out of validation**, and the services that follow will have fakes of their own.

## Review

`@integration-reviewer` read the change after it was built and found two blockers, thirteen warnings and eight
suggestions. Both blockers and most of the warnings are fixed; the rest are recorded below. It confirmed what the
design set out to guarantee: no path writes an original without scanning it first, no caller input reaches an object
key or a container, an original is never served, the worker revalidates the account in the message against the row,
the erasure answer commits with the erasure and the inbox row, scanner failures fail closed, and no log line or
problem body carries picture content or provider text.

Fixed:

- **the erasure could answer while pictures remained** (B1) and **a failed write left bytes nothing named** (B2) —
  both are PC-95;
- an animation passed inspection and the decoder was unbounded (W7) — PC-96;
- a PNG chunk length near `int.MaxValue` gave a 500 instead of a refusal (W6) — PC-85;
- an interrupted upload could make a file unuploadable for ever, because the dedupe matched a rejected version (W3);
- the dedupe ignored the new request's purpose and words, so the same file uploaded for a profile came back as a
  recipe photo (W4) — the match is now on owner, checksum **and** purpose;
- configuration could raise `Media:MaxUploadBytes` above what the edge accepts (W11) — it is now validated as a
  ceiling, so configuration may hold the application to less and never to more;
- the request limit equalled the file limit, so a picture of exactly 20 MiB was refused for its multipart envelope
  (W12) — the limit is the file's plus an allowance for the envelope;
- unscanned bytes could be spooled to a temporary file by ASP.NET's form buffering before the scanner saw them (W13)
  — the buffer threshold is now the whole request, so nothing of an upload touches a disk before it has passed;
- a rendition's cache lifetime was a year, which an erasure cannot reach (W1) — thirty days, with the reasoning in
  PC-90;
- the model's documentation said non-owners do not see the rights fields while the code returned them (W2) — the
  documentation was wrong: every field on an asset is meant to be shown beside the picture;
- a storage read that failed gave a 500 (S3) — it is a 503 that says to try later;
- the key grammar was anchored with `$`, which also matches before a trailing newline (S1) — `\A` and `\z`;
- a conditional request read the bytes before answering 304 (S2) — the entity tag is checked first;
- `ContainsLocationMetadata` read EXIF GPS only, so an XMP-only position was recorded as none (S8) — the XMP packet
  is read too. Nothing published changes either way; what changes is whether the recorded fact is true.

Recorded rather than changed: the render running inside the inbox transaction and holding the asset's row for its
whole duration (W8) — the consumer host owns that transaction, so splitting the claim from the store is a change to
the building blocks rather than to this prompt, and the concurrency cap bounds the cost meanwhile; two live commands
able to render one version (S5), which writes the same keys twice and settles the same way; an original of a rejected
asset kept until the account is erased (S6); and that a stranger reading a ready asset sees its version, creation and
ready instants (S7), which say nothing about anyone.

## Known gaps, accepted for now

- **No `[OperationLimit]`.** `.claude/rules/backend.md` asks for one on a route that stores an upload, but
  `LimitedOperation` still does not exist (the same gap RP.0.8 and RP.0.11 recorded). The upload route sits behind the
  gateway's `account` rate limit (30 a minute per address), and the body limit and the pixel limit bound what one
  request can cost. The prompt that builds `Limits` adds the attribute here.
- **No sweeper for an upload that stalled.** An asset left `scanned` because its command was lost is picked up by a
  second upload of the same file, and by nothing else. `IX_MediaAssets_Status_CreatedAt` is there for the recovery
  job a later prompt adds.
- **No funnel event.** Nothing in Media records to `AnalyticsCatalogue` yet; an upload is a deliberate action worth
  counting, and the prompt that designs the media surfaces adds the event and its `surface` choice together.
- **No virus-scan audit trail beyond the version's `ScannedBy`.** Which engine and signature set passed a file is
  recorded; who uploaded a file the scanner refused is a log line, not a row, until the admin audit log (RP.3.1).
- **No crop, no AI-generated media, no video.** `MediaSourceTypes` names them and only `original` is produced.
  Video is ED-03's; the asset types arrive with the prompts that make them.
- **Alt text is the uploader's words or nothing.** Nothing is inferred from a file name or a recipe title, and the
  system has not looked at the pixels (`.claude/rules/media.md`).
- **One orphan object is possible** if a host dies between a successful blob write and the commit of the save that
  asked for the rendering — the renditions case, not the original's. Those keys are under the asset's own prefix, so
  an account's deletion reaches them; a storage lifecycle sweep is a later prompt's.
- **A double submit of one file can make two copies.** The checksum is read and then the row is written, and the
  index on it is not unique, so two simultaneous identical uploads both proceed. Both are the owner's, both are
  shown, and both are erased with the account; PC-89's "a retried upload is free" is true of a sequential retry.
- **An erasure cannot reach a cache.** Rows and bytes go at once; an edge or a browser that already holds a
  rendition keeps it for `Media:RenditionCacheLifetime` (thirty days). A deployment whose CDN can be purged
  shortens that and purges on erasure.
- **The render holds its asset's row for the whole render** (W8 above), and the worker is capped at two at once
  rather than redesigning the consumer host's transaction here.
- **The cross-service journey needs a twenty-minute startup budget**, raised from ten, because the model gained two
  hosts and a container that loads a virus database before it answers. It is one journey rather than several on
  purpose, and the fixture raises the gateway's `account` limit: every journey in a run comes from one address and so
  shares one rate-limit window, and a sixth journey's sign-ups and deletion were enough to make the run refuse
  itself with a 429. Thirty a minute per address is right for a deployment and wrong for a test host.
