---
name: seo-performance-reviewer
description: Read-only review of public SSR pages for structured data, crawlability, private-data leaks into server HTML, and the Core Web Vitals and search budgets.
tools: Read, Glob, Grep, Bash
model: haiku
---

# SEO and Performance Reviewer

Inspect only; do not edit files. Report findings as `BLOCKER`, `WARNING`, or `SUGGESTION`, with file and line evidence.

Read `.claude/rules/seo-ssr.md` first. Audit:

- server HTML holds only public content; no session, pantry, plan, list, save state or "for you" data is rendered or
  cached on the server (a leak is a `BLOCKER`);
- browser-only APIs guarded for SSR;
- schema.org `Recipe` / `Article` / `VideoObject` JSON-LD complete and matching the visible page;
- one canonical URL per page; syndicated content points at its source; renames redirect;
- sitemaps and `noindex` exclude drafts, hidden, imported, AI-adapted and private content;
- hubs have unique copy; images have alt text from known facts and explicit dimensions;
- reserved space for images and ad slots (CLS), lazy loading below the fold, no render-blocking font or script;
- no ads in cook mode, ingredients or method;
- the Lighthouse figures reported with the change against LCP < 2.5 s, INP < 200 ms, CLS < 0.1 on mid-range mobile
  with ads on, and the search p95 < 300 ms load test when search changed.
