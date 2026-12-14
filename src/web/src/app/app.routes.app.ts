import { Routes } from '@angular/router';

import { SiteFrameComponent } from './core/frame/site-frame.component';
import { signedInGuard, signedOutGuard } from './core/session.guards';

/**
 * The signed-in half: pantry, shopping lists, meal plans, recipe box, submissions, settings, moderation and the
 * editorial CMS (`.claude/rules/frontend.md`). Client-rendered, served under `/app/` by `PantryCooks.Web`, so
 * every path here is relative to that base href. Each page arrives with its own prompt, and each declares its
 * own `data: { tone }` and `data: { pageWidth }` for the page frame.
 *
 * `recipe-box` (RP.1.19) is the account's saved recipes, their folders and the private note on each.
 *
 * `admin/catalog/ingredients` (RP.0.9) is the catalogue editors' library of canonical ingredients and the page for each.
 *
 * `admin/moderation` (RP.3.2) is the moderators' queue: everything a member has written that is waiting to be judged,
 * and what was decided about it.
 *
 * `account/…` (RP.0.5) are the pages about the account itself — signing up and in, an address confirmed, a password
 * reset or changed — the account's preferences (RP.0.7), and its privacy choices, data export and deletion (RP.0.8).
 * Each is one short form, so the reading width. The doors into the account — signing in and up, an address confirmed,
 * a forgotten or reset password — declare `data: { door }`: the frame draws them beside a food photograph, with no
 * header or footer, and the door names the photograph.
 * Confirming an address and resetting a password need no guard: the link in the email is what they act on.
 *
 * Every page sits in `SiteFrameComponent`, whose `<main>` is the page frame: the one gutter, the width the route
 * asks for and the space between the page's blocks. A page frames nothing of its own.
 */
const pages: Routes = [
  {
    path: '',
    pathMatch: 'full',
    data: { pageWidth: 'reading' },
    loadComponent: () => import('./features/start/start.component').then((m) => m.StartComponent),
  },
  {
    // The recipe box (RP.1.19, BR-03): a library of what this account has saved, its folders and its notes. The
    // standard width, as a grid of cards, and the signed-in guard because every route it reads is the session's.
    path: 'recipe-box',
    title: 'Your recipe box · PantryCooks',
    canActivate: [signedInGuard],
    loadComponent: () => import('./features/recipe-box/recipe-box.component').then((m) => m.RecipeBoxComponent),
  },
  {
    path: 'account',
    data: { pageWidth: 'reading' },
    children: [
      {
        path: 'sign-in',
        data: { door: 'sign-in' },
        title: 'Sign in · PantryCooks',
        canActivate: [signedOutGuard],
        loadComponent: () => import('./features/account/sign-in/sign-in.component').then((m) => m.SignInComponent),
      },
      {
        path: 'sign-up',
        data: { door: 'sign-up' },
        title: 'Create your account · PantryCooks',
        canActivate: [signedOutGuard],
        loadComponent: () => import('./features/account/sign-up/sign-up.component').then((m) => m.SignUpComponent),
      },
      {
        path: 'confirm-email',
        data: { door: 'confirm' },
        title: 'Confirm your email address · PantryCooks',
        loadComponent: () =>
          import('./features/account/confirm-email/confirm-email.component').then((m) => m.ConfirmEmailComponent),
      },
      {
        path: 'forgot-password',
        data: { door: 'password' },
        title: 'Reset your password · PantryCooks',
        loadComponent: () =>
          import('./features/account/forgot-password/forgot-password.component').then((m) => m.ForgotPasswordComponent),
      },
      {
        path: 'reset-password',
        data: { door: 'password' },
        title: 'Choose a new password · PantryCooks',
        loadComponent: () =>
          import('./features/account/reset-password/reset-password.component').then((m) => m.ResetPasswordComponent),
      },
      {
        path: 'password',
        title: 'Change your password · PantryCooks',
        canActivate: [signedInGuard],
        loadComponent: () =>
          import('./features/account/change-password/change-password.component').then((m) => m.ChangePasswordComponent),
      },
      {
        path: 'privacy',
        title: 'Privacy and your data · PantryCooks',
        canActivate: [signedInGuard],
        loadComponent: () => import('./features/account/privacy/privacy.component').then((m) => m.PrivacyComponent),
      },
      {
        path: 'preferences',
        title: 'Your preferences · PantryCooks',
        canActivate: [signedInGuard],
        loadComponent: () =>
          import('./features/account/preferences/preferences.component').then((m) => m.PreferencesComponent),
      },
    ],
  },
  {
    // The moderation queue (RP.3.2, AD-02): the Moderator role's alone, which the server decides on every request;
    // the page says so when it refuses. A library at the standard width, with each decision in a drawer.
    path: 'admin/moderation',
    title: 'Moderation queue · PantryCooks',
    canActivate: [signedInGuard],
    loadComponent: () =>
      import('./features/admin/moderation/queue/moderation-queue.component').then((m) => m.ModerationQueueComponent),
  },
  {
    // The catalogue editors' pages (RP.0.9): the Editor role's alone, which the server decides on every request; the
    // page says so when it refuses. The library is a grid of cards at the standard width; an ingredient is one form.
    path: 'admin/catalog/ingredients',
    canActivate: [signedInGuard],
    children: [
      {
        path: '',
        title: 'Ingredient catalogue · PantryCooks',
        loadComponent: () =>
          import('./features/admin/catalog/ingredient-library/ingredient-library.component').then(
            (m) => m.IngredientLibraryComponent,
          ),
      },
      {
        path: 'new',
        title: 'New ingredient · PantryCooks',
        data: { pageWidth: 'reading' },
        loadComponent: () =>
          import('./features/admin/catalog/ingredient-editor/ingredient-editor.component').then(
            (m) => m.IngredientEditorComponent,
          ),
      },
      {
        path: ':id',
        title: 'Ingredient · PantryCooks',
        data: { pageWidth: 'reading' },
        loadComponent: () =>
          import('./features/admin/catalog/ingredient-editor/ingredient-editor.component').then(
            (m) => m.IngredientEditorComponent,
          ),
      },
    ],
  },
];

export const routes: Routes = [{ path: '', component: SiteFrameComponent, data: { half: 'app' }, children: pages }];
