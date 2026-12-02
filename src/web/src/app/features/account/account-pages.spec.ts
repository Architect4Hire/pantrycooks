import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';

import { Outcome, Problem } from '../../models/account.models';
import { AccountApiService } from '../../services/account-api.service';
import { SessionService, SessionState } from '../../services/session.service';
import { StartComponent } from '../start/start.component';
import { ChangePasswordComponent } from './change-password/change-password.component';
import { ConfirmEmailComponent } from './confirm-email/confirm-email.component';
import { ForgotPasswordComponent } from './forgot-password/forgot-password.component';
import { ResetPasswordComponent } from './reset-password/reset-password.component';
import { SignInComponent } from './sign-in/sign-in.component';
import { SignUpComponent } from './sign-up/sign-up.component';

@Component({ template: 'elsewhere' })
class ElsewhereComponent {}

const OK: Outcome<true> = { ok: true, value: true };

function refused(code: string, title: string, fieldErrors: Record<string, string[]> = {}): Outcome<never> {
  const problem: Problem = { status: 400, code, title, fieldErrors, retry: 'none' };
  return { ok: false, problem };
}

const settle = () => new Promise((resolve) => setTimeout(resolve));

describe('the account pages (RP.0.5)', () => {
  let accounts: jasmine.SpyObj<AccountApiService>;
  let session: { state: ReturnType<typeof signal<SessionState>>; signIn: jasmine.Spy; signedOutElsewhere: jasmine.Spy };
  let harness: RouterTestingHarness;

  const page = () => harness.routeNativeElement as HTMLElement;
  const text = () => page().textContent?.replace(/\s+/g, ' ') ?? '';
  const input = (id: string) => page().querySelector<HTMLInputElement>(`#${id}`)!;
  const type = (id: string, value: string) => {
    const field = input(id);
    field.value = value;
    field.dispatchEvent(new Event('input'));
    // As the browser does after a keystroke: the signal the field wrote is rendered back before anything else.
    harness.detectChanges();
  };
  const submit = async () => {
    page()
      .querySelector<HTMLFormElement>('form')!
      .dispatchEvent(new Event('submit', { cancelable: true }));
    await settle();
    harness.detectChanges();
    await harness.fixture.whenStable();
    // ngModel writes a value it was handed back in a later tick; let it land before the test reads a field.
    await settle();
    harness.detectChanges();
  };
  const path = () => TestBed.inject(Router).url;

  beforeEach(async () => {
    accounts = jasmine.createSpyObj<AccountApiService>('AccountApiService', [
      'register',
      'confirmEmail',
      'resendConfirmation',
      'requestPasswordReset',
      'resetPassword',
      'changePassword',
      'getAccount',
    ]);
    const state = signal<SessionState>({ status: 'signed-out' });
    session = {
      state,
      signIn: jasmine.createSpy('signIn'),
      signedOutElsewhere: jasmine.createSpy('signedOutElsewhere'),
    };

    TestBed.configureTestingModule({
      providers: [
        provideRouter([
          { path: '', component: StartComponent },
          { path: 'account/sign-in', component: SignInComponent },
          { path: 'account/sign-up', component: SignUpComponent },
          { path: 'account/confirm-email', component: ConfirmEmailComponent },
          { path: 'account/forgot-password', component: ForgotPasswordComponent },
          { path: 'account/reset-password', component: ResetPasswordComponent },
          { path: 'account/password', component: ChangePasswordComponent },
          { path: 'pantry', component: ElsewhereComponent },
        ]),
        { provide: AccountApiService, useValue: accounts },
        {
          provide: SessionService,
          useValue: {
            session: state.asReadonly(),
            signIn: session.signIn,
            signedOutElsewhere: session.signedOutElsewhere,
            ensureChecked: () => Promise.resolve(),
            refresh: () => Promise.resolve(),
            signOut: () => Promise.resolve(),
          },
        },
      ],
    });
    harness = await RouterTestingHarness.create();
  });

  describe('sign in', () => {
    it('signs in and goes back to the page that asked, never to another site', async () => {
      session.signIn.and.resolveTo({ ok: true, value: undefined });
      await harness.navigateByUrl('/account/sign-in?returnUrl=%2Fpantry');

      type('sign-in-email', ' sam@example.com ');
      type('sign-in-password', 'correct horse battery');
      await submit();

      expect(session.signIn).toHaveBeenCalledWith('sam@example.com', 'correct horse battery');
      expect(path()).toBe('/pantry');
    });

    it('says the refusal in the server’s words, empties the password and keeps the address', async () => {
      session.signIn.and.resolveTo(refused('account.signin.failed', 'That email and password did not match.'));
      await harness.navigateByUrl('/account/sign-in');

      type('sign-in-email', 'sam@example.com');
      type('sign-in-password', 'not it');
      await submit();

      expect(page().querySelector('[role="alert"]')?.textContent).toContain('That email and password did not match.');
      expect(input('sign-in-password').value).toBe('');
      expect(input('sign-in-email').value).toBe('sam@example.com');
      expect(path()).toBe('/account/sign-in');
    });

    it('offers to send the link again for an unconfirmed address, and says when it has', async () => {
      session.signIn.and.resolveTo(
        refused('account.signin.email_unconfirmed', 'Confirm your email address before you sign in.'),
      );
      accounts.resendConfirmation.and.resolveTo(OK);
      await harness.navigateByUrl('/account/sign-in');

      type('sign-in-email', 'sam@example.com');
      type('sign-in-password', 'correct horse battery');
      await submit();

      const resend = [...page().querySelectorAll('button')].find((button) =>
        button.textContent?.includes('Send the link again'),
      )!;
      resend.click();
      await settle();
      harness.detectChanges();

      expect(accounts.resendConfirmation).toHaveBeenCalledWith('sam@example.com');
      expect(text()).toContain('We have sent a new link to sam@example.com');
    });

    it('asks for both fields before it asks the gateway', async () => {
      await harness.navigateByUrl('/account/sign-in');
      await submit();

      expect(session.signIn).not.toHaveBeenCalled();
      expect(text()).toContain('Enter your email address and password.');
    });

    it('says why it was opened', async () => {
      await harness.navigateByUrl('/account/sign-in?reason=password-changed');
      expect(text()).toContain('every device signed in to your account has been signed out');
    });
  });

  describe('sign up', () => {
    it('puts each refused field’s message on that field, and clears it when the field changes', async () => {
      accounts.register.and.resolveTo(
        refused('account.registration.invalid', 'Check the highlighted fields.', {
          password: ['Use at least 12 characters.'],
        }),
      );
      await harness.navigateByUrl('/account/sign-up');

      type('sign-up-name', 'Sam');
      type('sign-up-email', 'sam@example.com');
      type('sign-up-password', 'short');
      await submit();

      expect(input('sign-up-password').getAttribute('aria-invalid')).toBe('true');
      expect(text()).toContain('Use at least 12 characters.');

      type('sign-up-password', 'correct horse battery');
      harness.detectChanges();
      expect(text()).not.toContain('Use at least 12 characters.');
    });

    it('goes on to “Check your email” whatever the address, and can send the link again', async () => {
      accounts.register.and.resolveTo(OK);
      accounts.resendConfirmation.and.resolveTo(OK);
      await harness.navigateByUrl('/account/sign-up');

      type('sign-up-name', 'Sam');
      type('sign-up-email', 'sam@example.com');
      type('sign-up-password', 'correct horse battery');
      await submit();

      expect(accounts.register).toHaveBeenCalledWith('sam@example.com', 'correct horse battery', 'Sam');
      expect(text()).toContain('Check your email');
      expect(page().querySelector('form')).toBeNull();

      [...page().querySelectorAll('button')]
        .find((button) => button.textContent?.includes('Send the link again'))!
        .click();
      await settle();
      harness.detectChanges();
      expect(text()).toContain('Sent again.');
    });
  });

  describe('confirm email', () => {
    it('confirms from the link and takes the token out of the address bar', async () => {
      accounts.confirmEmail.and.resolveTo(OK);
      await harness.navigateByUrl('/account/confirm-email#email=sam%40example.com&token=abc123');
      await settle();
      harness.detectChanges();

      expect(accounts.confirmEmail).toHaveBeenCalledWith('sam@example.com', 'abc123');
      expect(path()).toBe('/account/confirm-email');
      expect(text()).toContain('sam@example.com is confirmed');
    });

    it('offers a new link when the one followed is spent', async () => {
      accounts.confirmEmail.and.resolveTo(
        refused('account.email_confirmation.invalid_token', 'This confirmation link is invalid or has expired.'),
      );
      accounts.resendConfirmation.and.resolveTo(OK);
      await harness.navigateByUrl('/account/confirm-email#email=sam%40example.com&token=used');
      await settle();
      harness.detectChanges();

      expect(text()).toContain('invalid or has expired');
      expect(input('confirm-email-address').value).toBe('sam@example.com');
      await submit();
      expect(accounts.resendConfirmation).toHaveBeenCalledWith('sam@example.com');
    });

    it('says the page needs the link when it was opened without one', async () => {
      await harness.navigateByUrl('/account/confirm-email');
      expect(accounts.confirmEmail).not.toHaveBeenCalled();
      expect(text()).toContain('needs the link from your confirmation email');
    });
  });

  describe('forgot and reset', () => {
    it('says the same thing for any address once a reset is asked for', async () => {
      accounts.requestPasswordReset.and.resolveTo(OK);
      await harness.navigateByUrl('/account/forgot-password');

      type('forgot-password-email', 'nobody@example.com');
      await submit();

      expect(text()).toContain('If nobody@example.com has a PantryCooks account, a reset link is on its way.');
    });

    it('sets the new password from the link, then sends the browser to sign in', async () => {
      accounts.resetPassword.and.resolveTo(OK);
      await harness.navigateByUrl('/account/reset-password#email=sam%40example.com&token=abc123');
      harness.detectChanges();

      type('reset-password-new', 'a brand new passphrase');
      await submit();

      expect(accounts.resetPassword).toHaveBeenCalledWith('sam@example.com', 'abc123', 'a brand new passphrase');
      expect(session.signedOutElsewhere).toHaveBeenCalled();
      expect(path()).toBe('/account/sign-in?reason=password-reset');
    });

    it('points to a new link when the one followed is spent', async () => {
      accounts.resetPassword.and.resolveTo(
        refused('account.password_reset.invalid_token', 'This reset link is invalid or has expired.'),
      );
      await harness.navigateByUrl('/account/reset-password#email=sam%40example.com&token=used');
      harness.detectChanges();
      type('reset-password-new', 'a brand new passphrase');
      await submit();
      expect(page().querySelector('a[href$="/account/forgot-password"]')).not.toBeNull();
    });

    it('says the page needs the link when it was opened without one', async () => {
      await harness.navigateByUrl('/account/reset-password');
      expect(text()).toContain('needs the link from your reset email');
      expect(page().querySelector('form')).toBeNull();
    });
  });

  describe('change password', () => {
    it('changes it, then signs this browser out and says why at sign-in', async () => {
      accounts.changePassword.and.resolveTo(OK);
      await harness.navigateByUrl('/account/password');

      type('change-password-current', 'correct horse battery');
      type('change-password-new', 'a brand new passphrase');
      await submit();

      expect(accounts.changePassword).toHaveBeenCalledWith('correct horse battery', 'a brand new passphrase');
      expect(session.signedOutElsewhere).toHaveBeenCalled();
      expect(path()).toBe('/account/sign-in?reason=password-changed');
    });

    it('says a wrong current password at that field', async () => {
      accounts.changePassword.and.resolveTo(
        refused('account.password_change.invalid', 'Check the highlighted fields.', {
          currentPassword: ['Your current password is not right.'],
        }),
      );
      await harness.navigateByUrl('/account/password');

      type('change-password-current', 'not it');
      type('change-password-new', 'a brand new passphrase');
      await submit();

      expect(input('change-password-current').getAttribute('aria-invalid')).toBe('true');
      expect(text()).toContain('Your current password is not right.');
    });
  });

  describe('the start page', () => {
    it('offers sign in to a visitor and sign out to an account', async () => {
      await harness.navigateByUrl('/');
      expect(text()).toContain('Sign in');
      expect(text()).toContain('Create an account');

      session.state.set({ status: 'signed-in', displayName: 'Sam' });
      harness.detectChanges();
      expect(text()).toContain('Welcome, Sam.');
      expect(text()).toContain('Sign out');
    });
  });
});
