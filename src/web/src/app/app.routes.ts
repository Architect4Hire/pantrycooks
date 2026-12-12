import { Routes } from '@angular/router';

import { SiteFrameComponent } from './core/frame/site-frame.component';
import { homePageResolver } from './public/home/home-page.resolver';
import { recipePageResolver } from './public/recipe/recipe-page.resolver';
import { searchPageResolver } from './public/search/search-page.resolver';

/**
 * The public, server-rendered half: home (RP.1.17), recipe (RP.1.10), article, hub, search, profile and collection
 * (`.claude/rules/seo-ssr.md`). Served at `/` by `PantryCooks.Ssr`, which the gateway routes every public path
 * to. Each page arrives with its own prompt.
 *
 * The signed-in half has its own table, `app.routes.app.ts`, which the `build-app` target swaps in: it is the
 * same application built for a different base href, so the two halves share components without sharing routes.
 *
 * Every page sits in `SiteFrameComponent` (the site header, the page, the footer). On a public page the frame draws
 * no gutter or width of its own: each section frames itself from the public tokens.
 */
const pages: Routes = [
  {
    // The home feed (RP.1.17): read before the page renders, which also sets the response's 503, so the server's
    // HTML holds the rows and the page reads with JavaScript off.
    path: '',
    pathMatch: 'full',
    resolve: { home: homePageResolver },
    loadComponent: () => import('./public/home/home.component').then((m) => m.HomeComponent),
  },
  {
    // A recipe (RP.1.10): read before the page renders, which also sets the response's 301, 404 or 503. A new slug
    // reads again; the same slug with a different fragment (a step's anchor) does not.
    path: 'recipes/:slug',
    resolve: { page: recipePageResolver },
    runGuardsAndResolvers: 'paramsChange',
    loadComponent: () => import('./public/recipe/recipe-page.component').then((m) => m.RecipePageComponent),
  },
  {
    // Search (RP.1.13): read before the page renders, which also sets the response's 400 or 503. A new search, a new
    // order or a later page is a change of query, and reads again.
    path: 'search',
    resolve: { search: searchPageResolver },
    runGuardsAndResolvers: 'paramsOrQueryParamsChange',
    loadComponent: () => import('./public/search/search-page.component').then((m) => m.SearchPageComponent),
  },
  {
    // The design-system showcase (RP.0.4): every part of @pantry-cooks/ui, server-rendered so each is proven safe
    // to render on the server, and marked noindex by the page itself. Outside the page contract by design.
    path: 'design-system',
    title: 'Design system · PantryCooks',
    loadComponent: () => import('./showcase/showcase.component').then((m) => m.ShowcaseComponent),
  },
];

export const routes: Routes = [{ path: '', component: SiteFrameComponent, data: { half: 'public' }, children: pages }];
