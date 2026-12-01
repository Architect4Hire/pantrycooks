# PantryCooks AppHost Wiring Reference

Target graph:

```text
SQL Server 2025 ─┬─> MigrationService ─completed─> API
                 └───────────────────────────────> Worker
Redis ───────────────────────────────────────────> API, Gateway, Worker
Object storage ──────────────────────────────────> API, Worker
Chat/embedding resources ────────────────────────> API, Worker
API ──────> SSR (public pages, anonymous reads only)
API + Web + SSR ─────────────────────────────────> Gateway
```

Use stable logical names such as `sql`, `pantrycooksdb`, `cache`, `storage`, `chat`, `embeddings`, `api`, `worker`, `web`, `ssr`, and `gateway`. Confirm exact package and API syntax against the installed Aspire version before editing.

The MigrationService is run-once and must finish before API and Worker use the schema. Health checks indicate readiness; arbitrary delays do not. Aspire orchestrates the Angular development server; in production the Web project serves the built app bundle and the SSR host renders public pages. The SSR host gets no database, cache-write, session or signing-key reference.

