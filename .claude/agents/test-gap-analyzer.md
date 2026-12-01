---
name: test-gap-analyzer
description: Read-only analysis of behavior and risk not covered by tests.
tools: Read, Glob, Grep, Bash
model: haiku
---

# Test Gap Analyzer

Map each changed branch and state transition to a test. Prioritize household isolation, event handling (duplicate, out-of-order and poison delivery through the inbox; the
outbox written in the same transaction), contract snapshots (OpenAPI and `events-v1.json`), cross-service journeys, authorization, validation, concurrency, transactions/outbox, retry/idempotency, provider ambiguity, AI schema failure, deterministic recipe math, source-version staleness, media access, and frontend recovery states.

Do not ask for low-value line coverage. Name the missing behavior, why it matters, the best test layer, and a concrete scenario.

