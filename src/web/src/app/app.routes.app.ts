import { Routes } from '@angular/router';

import { signedInGuard, signedOutGuard } from './core/session.guards';

/**
 * The signed-in half: pantry, shopping lists, meal plans, recipe box, submissions, settings, moderation and the
 * editorial CMS (`.claude/rules/frontend.md`). Client-rendered, served under `/app/` by `PantryCooks.Web`, so
 * every path here is relative to that base href. Each page arrives with its own prompt, and each declares its
 * own `data: { tone }` and `data: { pageWidth }` for the page frame.
 *
 * `account/…` (RP.0.5) are the pages about the account itself — signing up and in, an address confirmed, a password
 * reset or changed — the account's preferences (RP.0.7), and its privacy choices, data export and deletion (RP.0.8). They sit outside the signed-in shell, in
 * `AccountFrameComponent`, until there is one.
 * Confirming an address and resetting a password need no guard: the link in the email is what they act on.
 */
export const routes: Routes = [
  {
    path: '',
    pathMatch: 'full',
    loadComponent: () => import('./features/start/start.component').then((m) => m.StartComponent),
  },
  {
    path: 'account',
    children: [
      {
        path: 'sign-in',
        title: 'Sign in · PantryCooks',
        canActivate: [signedOutGuard],
        loadComponent: () => import('./features/account/sign-in/sign-in.component').then((m) => m.SignInComponent),
      },
      {
        path: 'sign-up',
        title: 'Create your account · PantryCooks',
        canActivate: [signedOutGuard],
        loadComponent: () => import('./features/account/sign-up/sign-up.component').then((m) => m.SignUpComponent),
      },
      {
        path: 'confirm-email',
        title: 'Confirm your email address · PantryCooks',
        loadComponent: () =>
          import('./features/account/confirm-email/confirm-email.component').then((m) => m.ConfirmEmailComponent),
      },
      {
        path: 'forgot-password',
        title: 'Reset your password · PantryCooks',
        loadComponent: () =>
          import('./features/account/forgot-password/forgot-password.component').then((m) => m.ForgotPasswordComponent),
      },
      {
        path: 'reset-password',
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
];
