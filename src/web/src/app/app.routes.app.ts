import { Routes } from '@angular/router';

/**
 * The signed-in half: pantry, shopping lists, meal plans, recipe box, submissions, settings, moderation and the
 * editorial CMS (`.claude/rules/frontend.md`). Client-rendered, served under `/app/` by `PantryCooks.Web`, so
 * every path here is relative to that base href. Each page arrives with its own prompt, and each declares its
 * own `data: { tone }` and `data: { pageWidth }` for the page frame.
 */
export const routes: Routes = [
  {
    path: '',
    pathMatch: 'full',
    loadComponent: () => import('./features/start/start.component').then((m) => m.StartComponent),
  },
];
