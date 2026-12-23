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
 * `submit` (RP.3.5, CM-01) is the recipes this account has written: the library of them, and the guided form for
 * one. A recipe written here reaches the public through moderation and through nothing else.
 *
 * `admin/catalog/ingredients` (RP.0.9) is the catalogue editors' library of canonical ingredients and the page for each,
 * and `admin/catalog/taxonomy` (AD-04, RP.4.5) their library of the terms a recipe is described by and the words of the
 * pages those terms have.
 *
 * `admin/moderation` (RP.3.2) is the moderators' queue: everything a member has written that is waiting to be judged,
 * and what was decided about it.
 *
 * `admin/cms` (AD-01, RP.4.1) is the editorial desk: every piece the desk is working on, and the moves through the
 * workflow — written, reviewed, approved, scheduled, published, archived — and `admin/cms/test-kitchen` (ED-01,
 * RP.4.2) the recipes our own kitchen has cooked, with the date and what it found, and `admin/cms/contributors`
 * (ED-09, RP.4.3) the pages whose names go under a piece's title, and `admin/cms/articles/:id` (ED-02, RP.4.4) one
 * article's own head and body.
 *
 * `admin/commerce/affiliate-links` (GR-09, RP.4.6) is the desk's library of the links to equipment and ingredients that
 * recipe pages and articles show.
 *
 * `households` (AC-02, RP.5.1) is who this account shares with: the library of its households, the page of each, and
 * `households/join`, where an invitation's link leads. `households/:slug/meal-plan` (MP-01, RP.5.8) is the week the
 * household is planning: breakfast, lunch, dinner and snack, every day.
 *
 * `account/…` (RP.0.5) are the pages about the account itself — signing up and in, an address confirmed, a password
 * reset or changed — the account's preferences (RP.0.7), its public profile (RP.3.9), and its privacy choices, data
 * export and deletion (RP.0.8).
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
    // Households (AC-02, RP.5.1). `join` has no guard on purpose: the guard would copy the invitation's token into the
    // sign-in page's query string, so the page asks who is signed in itself. It comes before `:slug`, which it is not.
    path: 'households',
    children: [
      {
        path: '',
        title: 'Your households · PantryCooks',
        canActivate: [signedInGuard],
        loadComponent: () => import('./features/households/households.component').then((m) => m.HouseholdsComponent),
      },
      {
        path: 'join',
        title: 'Your invitation · PantryCooks',
        data: { pageWidth: 'reading' },
        loadComponent: () =>
          import('./features/households/join-household.component').then((m) => m.JoinHouseholdComponent),
      },
      {
        // A household's shopping list (SL-01, RP.5.2): the orange of the shopping area. With no list named, the
        // household's first, whose own address the page then takes (RP.5.5).
        path: ':slug/shopping-list',
        title: 'Shopping list · PantryCooks',
        canActivate: [signedInGuard],
        data: { tone: 'orange' },
        loadComponent: () =>
          import('./features/households/shopping-list.component').then((m) => m.ShoppingListComponent),
      },
      {
        // One of a household's named lists (SL-05, RP.5.5).
        path: ':slug/shopping-lists/:listId',
        title: 'Shopping list · PantryCooks',
        canActivate: [signedInGuard],
        data: { tone: 'orange' },
        loadComponent: () =>
          import('./features/households/shopping-list.component').then((m) => m.ShoppingListComponent),
      },
      {
        // The household's weekly meal plan (MP-01, RP.5.8): the amber of the planning area. With no week named, the
        // Monday the cook is in, whose own address the page then takes.
        path: ':slug/meal-plan',
        title: 'Meal plan · PantryCooks',
        canActivate: [signedInGuard],
        data: { tone: 'amber' },
        loadComponent: () => import('./features/households/meal-plan.component').then((m) => m.MealPlanComponent),
      },
      {
        // One week of it (MP-01, RP.5.8).
        path: ':slug/meal-plans/:weekStart',
        title: 'Meal plan · PantryCooks',
        canActivate: [signedInGuard],
        data: { tone: 'amber' },
        loadComponent: () => import('./features/households/meal-plan.component').then((m) => m.MealPlanComponent),
      },
      {
        path: ':slug',
        title: 'Household · PantryCooks',
        canActivate: [signedInGuard],
        data: { pageWidth: 'reading' },
        loadComponent: () => import('./features/households/household.component').then((m) => m.HouseholdComponent),
      },
    ],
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
      {
        // The account's own public profile (CM-08, RP.3.9): what a stranger reads, written here and judged by a
        // moderator before anyone else sees it.
        path: 'profile',
        title: 'Your public profile · PantryCooks',
        canActivate: [signedInGuard],
        loadComponent: () =>
          import('./features/account/profile/profile-editor.component').then((m) => m.ProfileEditorComponent),
      },
    ],
  },
  {
    // Writing a recipe (RP.3.5, CM-01): the account's own recipes as a library, and one of them as a flow. Both are
    // the session's, so both take the signed-in guard; nothing either writes is public before moderation.
    path: 'submit',
    canActivate: [signedInGuard],
    children: [
      {
        path: '',
        title: 'Your recipes · PantryCooks',
        loadComponent: () => import('./features/submit/submissions.component').then((m) => m.SubmissionsComponent),
      },
      {
        // A recipe not written yet. The first Continue creates the draft and replaces this with its own path, so
        // "new" is never a step to go back to.
        path: 'new',
        title: 'Write a recipe · PantryCooks',
        loadComponent: () =>
          import('./features/submit/flow/submission-flow.component').then((m) => m.SubmissionFlowComponent),
      },
      {
        path: ':id',
        title: 'Write a recipe · PantryCooks',
        loadComponent: () =>
          import('./features/submit/flow/submission-flow.component').then((m) => m.SubmissionFlowComponent),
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
    // The editorial desk (AD-01, RP.4.1): the four editorial roles' alone, which the server decides on every
    // request; the page says so when it refuses. A library at the standard width, with a piece — and every move
    // through the workflow — in a drawer. A piece's own page arrives with its body (RP.4.4).
    path: 'admin/cms',
    title: 'Editorial desk · PantryCooks',
    canActivate: [signedInGuard],
    loadComponent: () => import('./features/admin/cms/desk/cms-desk.component').then((m) => m.CmsDeskComponent),
  },
  {
    // One article on the desk (ED-02, RP.4.4): its head and the blocks it is built from, at reading width, because a
    // body does not fit a drawer. Its moves and its byline stay on the desk, where every piece's are.
    path: 'admin/cms/articles/:id',
    title: 'Article · PantryCooks',
    canActivate: [signedInGuard],
    data: { pageWidth: 'reading' },
    loadComponent: () => import('./features/admin/cms/articles/article.component').then((m) => m.ArticleComponent),
  },
  {
    // The desk's contributors (ED-09, RP.4.3): readable to the four editorial roles and writable by a writer or an
    // editor, which the server decides on every request; the page says so when it refuses. A library at the standard
    // width, with a contributor's page in a drawer. Every move through the workflow is taken on the desk itself,
    // because there is one workflow and one place to take a move through it.
    path: 'admin/cms/contributors',
    title: 'Contributors · PantryCooks',
    canActivate: [signedInGuard],
    loadComponent: () =>
      import('./features/admin/cms/contributors/contributors.component').then((m) => m.ContributorsComponent),
  },
  {
    // The test kitchen (ED-01, RP.4.2): readable to the four editorial roles and writable by the test kitchen alone,
    // which the server decides on every request; the page says so when it refuses. A library of verdicts at the
    // standard width, with the recipe and its notes in a drawer. A verdict has no page of its own, being a fact about
    // a recipe's page.
    path: 'admin/cms/test-kitchen',
    title: 'Test kitchen · PantryCooks',
    canActivate: [signedInGuard],
    loadComponent: () =>
      import('./features/admin/cms/test-kitchen/test-kitchen.component').then((m) => m.TestKitchenComponent),
  },
  {
    // The affiliate links (GR-09, RP.4.6): readable to the four editorial roles, because an article's writer picks one,
    // and an editor's alone to change, which the server decides on every request. One page: a link is a few fields, so
    // it opens in a drawer over the library.
    path: 'admin/commerce/affiliate-links',
    title: 'Affiliate links · PantryCooks',
    canActivate: [signedInGuard],
    loadComponent: () =>
      import('./features/admin/commerce/affiliate-links/affiliate-links-desk.component').then(
        (m) => m.AffiliateLinksDeskComponent,
      ),
  },
  {
    // The taxonomy's editors (AD-04, RP.4.5): the Editor role's alone, as the ingredients below are. One page: a term is
    // a few fields, so it opens in a drawer over the library.
    path: 'admin/catalog/taxonomy',
    title: 'Taxonomy · PantryCooks',
    canActivate: [signedInGuard],
    loadComponent: () =>
      import('./features/admin/catalog/taxonomy/taxonomy.component').then((m) => m.TaxonomyComponent),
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
