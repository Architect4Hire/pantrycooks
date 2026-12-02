import { RenderMode, ServerRoute } from '@angular/ssr';

export const serverRoutes: ServerRoute[] = [
  {
    // Rendered per request, not prerendered: a public page's content comes from the owning services' APIs and
    // changes without a build (`.claude/rules/seo-ssr.md`). Pages whose set of URLs is known and stable — the
    // hubs — may take `RenderMode.Prerender` in their own prompt.
    path: '**',
    renderMode: RenderMode.Server,
  },
];
