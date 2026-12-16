# Media

Media is its own service, with a `Worker` of its own for the rendering (RP.1.1,
`docs/architecture-decisions/rp-1-1-photo-pipeline.md`). Other services hold media **ids** and the facts from
`MediaReady` — the intrinsic size, the uploader's words, the credit and every rendition with its width — in a
projection of their own, and build a rendition's URL with `MediaRoutes.RenditionUrl` (Recipes is the first, RP.1.2;
Community is the second, RP.3.8, for the photographs on an "I made it" check-in, and since RP.3.9 for the picture on a
cook's profile — it keeps `review-photo` and `profile-photo`, the two purposes it draws, and each feature asks its own
question of that projection, because a face is not a picture of a dish).
They never read the media schema or blob containers directly.

Media bytes live in object storage; metadata, ownership, relationships, and processing status live in SQL.

## Asset types

- `Original`: user upload, immutable.
- `Imported`: obtained through an integration with recorded source and rights metadata.
- `Derived`: crop, resize, thumbnail, optimization, or format conversion tied to a source asset.
- `AiGenerated`: generated output with prompt-template and model provenance.

## Required metadata

Owner (author account or editorial), MIME type, byte size, dimensions/duration, checksum, source type, created time, processing status, alt text, rights/attribution, parent asset, crop/aspect variant, and AI provenance when applicable.

## Access and processing

- Never expose storage credentials or durable public container access. A container is created with no public access
  at all, stated by the code that makes it.
- No scanner, no upload: a gateway that cannot reach an engine reports it as unavailable and the request is refused.
  Nothing ever reports clean without looking.
- Authorize metadata first, then issue short-lived controlled access or proxy the content as designed.
- Validate type using file signatures, not extension alone; enforce size/dimension limits and malware scanning policy.
- Strip location and device metadata from every user upload before anything public is made from it; keep only the author's copyright fields where they ask.
- Processing is idempotent and runs as a durable background job: `Media.ProcessAsset.v1` on `media-requests`, written
  to Media's outbox in the upload's own transaction and handled by the Worker.
- An upload is scanned, then its row is written, then its bytes, then the command. The row before the bytes so that
  every object has a row that names it — an object written first would survive its account's deletion (PC-89).
- Deleting an original follows retention rules and accounts for derivatives and published references.

## The shared upload controls

- Every picture, wherever it enters or is embedded, is read by `Managers/FileInspection/ImageFileInspector`:
  PNG, JPEG, WebP and GIF walked end to end. Bytes after a format's own end are refused, and so is a ZIP
  directory reachable from the end of any file. The one allowance is complete JPEGs after a JPEG — a gain map,
  a depth map or a multi-picture file. A motion photo's video tail is refused. Do not write a module-private
  signature sniffer.
- Read untrusted bytes with `BoundedCopy`, never an unbounded `CopyToAsync`, when the whole file has to be in hand.
- Originals are stored privately; public pages only ever show renditions, which carry no metadata. A GPS position in
  an original is recorded (`MediaAssetVersion.ContainsLocationMetadata`) and never published.
- Renditions are responsive sizes in AVIF, WebP and JPEG behind the CDN, with explicit dimensions for layout.
- Video (ED-03) is transcoded for adaptive streaming and never published without captions.
- Object keys are built from server identifiers only and stay inside `Managers/Storage/ObjectKeyGrammar`. The store
  refuses anything outside it, and only a module's `*ObjectGateway` may take `IPrivateObjectStore`
  (`ObjectStoreBoundaryTests`).
- Every path that stores bytes from outside scans them through the DataLayer before writing, typed text included.
- A raised request-size limit is set both on the API action and on the gateway route.
  `UploadRouteLimitDriftTests` fails when the two disagree.

Alt text must describe known visible content. When the system has not analyzed the pixels, it must not claim image details from the filename or recipe alone.

