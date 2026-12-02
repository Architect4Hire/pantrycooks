import { Routes } from '@angular/router';

/**
 * The public, server-rendered half: home, recipe, article, hub, search, profile and collection
 * (`.claude/rules/seo-ssr.md`). Served at `/` by `PantryCooks.Ssr`, which the gateway routes every public path
 * to. Each page arrives with its own prompt.
 *
 * The signed-in half has its own table, `app.routes.app.ts`, which the `build-app` target swaps in: it is the
 * same application built for a different base href, so the two halves share components without sharing routes.
 */
export const routes: Routes = [
  {
    path: '',
    pathMatch: 'full',
    loadComponent: () => import('./public/home/home.component').then((m) => m.HomeComponent),
  },
  {
    // The design-system showcase (RP.0.4): every part of @pantry-cooks/ui, server-rendered so each is proven safe
    // to render on the server, and marked noindex by the page itself. Outside the page contract by design.
    path: 'design-system',
    title: 'Design system · PantryCooks',
    loadComponent: () => import('./showcase/showcase.component').then((m) => m.ShowcaseComponent),
  },
];
