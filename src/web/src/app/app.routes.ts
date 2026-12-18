import { Routes } from '@angular/router';

import { SiteFrameComponent } from './core/frame/site-frame.component';
import { HUB_KINDS } from './models/hub.models';
import { articlePageResolver } from './public/article/article-page.resolver';
import { browsePageResolver } from './public/browse/browse-page.resolver';
import { contributorPageResolver } from './public/contributor/contributor-page.resolver';
import { homePageResolver } from './public/home/home-page.resolver';
import { hubPageResolver } from './public/hub/hub-page.resolver';
import { profilePageResolver } from './public/profile/profile-page.resolver';
import { COOK_PATH, recipePageResolver } from './public/recipe/recipe-page.resolver';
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
    // Cook mode (RP.2.3): one step to a screen, full-screen and tomato, read through the recipe's own resolver at the
    // count and in the system the recipe page was showing. A step is a query parameter, so moving between steps is
    // not a navigation the resolver reads again for.
    path: COOK_PATH,
    resolve: { page: recipePageResolver },
    runGuardsAndResolvers: 'paramsChange',
    data: { frame: 'focus', tone: 'tomato' },
    loadComponent: () => import('./public/cook/cook-mode.component').then((m) => m.CookModeComponent),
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
    // Every category hub there is (RP.1.18): the page a hub's breadcrumb leads to, and one crawl entry to all of
    // them.
    path: 'browse',
    resolve: { browse: browsePageResolver },
    loadComponent: () => import('./public/browse/browse-page.component').then((m) => m.BrowsePageComponent),
  },
  // The category hubs (RP.1.18, BR-02): one route per kind, and the kind is the path's own first segment, so a
  // hub's address and the API route it is read from say the same word. The kind comes from the route's `data` and
  // never from the address, so only these three paths can ask Search for a hub.
  ...HUB_KINDS.map((kind) => ({
    path: `${kind}/:key`,
    data: { hubKind: kind },
    resolve: { hub: hubPageResolver },
    runGuardsAndResolvers: 'paramsChange' as const,
    loadComponent: () => import('./public/hub/hub-page.component').then((m) => m.HubPageComponent),
  })),
  {
    // A cook's public profile (RP.3.9): read before the page renders, which also sets the response's 404 or 503. A
    // new handle reads again. The address and the API route say the same word, as a hub's do (RP.1.18).
    path: 'profiles/:handle',
    resolve: { profile: profilePageResolver },
    runGuardsAndResolvers: 'paramsChange',
    loadComponent: () => import('./public/profile/profile-page.component').then((m) => m.ProfilePageComponent),
  },
  {
    // An article (ED-02, RP.4.4): read before the page renders, which also sets the response's 404 or 503, and with
    // it the card for every recipe it embeds — read from Search in one request, so the title, the rating and the
    // picture a reader sees are live rather than a copy.
    path: 'articles/:slug',
    resolve: { article: articlePageResolver },
    runGuardsAndResolvers: 'paramsChange',
    loadComponent: () => import('./public/article/article-page.component').then((m) => m.ArticlePageComponent),
  },
  {
    // A contributor's page (ED-09, RP.4.3): what a byline links to, read before the page renders, which also sets
    // the response's 404 or 503. The address and the API route say the same word, as a hub's and a profile's do.
    path: 'contributors/:slug',
    resolve: { contributor: contributorPageResolver },
    runGuardsAndResolvers: 'paramsChange',
    loadComponent: () =>
      import('./public/contributor/contributor-page.component').then((m) => m.ContributorPageComponent),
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
