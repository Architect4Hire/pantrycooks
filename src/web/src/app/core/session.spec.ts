import { HttpClient, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ActivatedRouteSnapshot, Router, RouterStateSnapshot, UrlTree, provideRouter } from '@angular/router';
import { firstValueFrom } from 'rxjs';

import { decodeProblem } from '../models/account.models';
import { AntiforgeryService } from '../services/antiforgery.service';
import { SessionService } from '../services/session.service';
import { ANTIFORGERY_HEADER, gatewayInterceptor } from './gateway.interceptor';
import { safeReturnUrl, signedInGuard, signedOutGuard } from './session.guards';

/** Lets the promise chains between a request and the next one settle. */
const settle = () => new Promise((resolve) => setTimeout(resolve));

describe('the browser session (RP.0.5)', () => {
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        provideHttpClient(withInterceptors([gatewayInterceptor])),
        provideHttpClientTesting(),
      ],
    });
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  describe('gatewayInterceptor', () => {
    it('puts the request token on an unsafe request to the gateway, fetching it once', async () => {
      const client = TestBed.inject(HttpClient);

      const first = firstValueFrom(client.post('/api/v1/account/registrations', {}));
      await settle();
      http.expectOne('/bff/antiforgery').flush({ requestToken: 'token-1' });
      await settle();
      const sent = http.expectOne('/api/v1/account/registrations');
      expect(sent.request.headers.get(ANTIFORGERY_HEADER)).toBe('token-1');
      sent.flush({});
      await first;

      const second = firstValueFrom(client.post('/bff/sign-out', {}));
      await settle();
      const signOut = http.expectOne('/bff/sign-out');
      expect(signOut.request.headers.get(ANTIFORGERY_HEADER)).toBe('token-1');
      signOut.flush({});
      await second;
    });

    it('leaves a safe request, and a request to anywhere else, without a token', async () => {
      const client = TestBed.inject(HttpClient);

      void firstValueFrom(client.get('/bff/session'));
      void firstValueFrom(client.post('https://elsewhere.example/api/v1/account', {}));
      await settle();

      expect(http.expectOne('/bff/session').request.headers.has(ANTIFORGERY_HEADER)).toBeFalse();
      expect(
        http.expectOne('https://elsewhere.example/api/v1/account').request.headers.has(ANTIFORGERY_HEADER),
      ).toBeFalse();
      http.expectNone('/bff/antiforgery');
    });

    it('fetches a fresh token and sends once more when the gateway refuses the one it had', async () => {
      const client = TestBed.inject(HttpClient);
      TestBed.inject(AntiforgeryService).setToken('stale');

      const answer = firstValueFrom(client.post('/bff/sign-in', {}));
      await settle();
      http
        .expectOne('/bff/sign-in')
        .flush({ code: 'antiforgery.invalid', title: 'No.' }, { status: 400, statusText: 'Bad Request' });
      await settle();
      http.expectOne('/bff/antiforgery').flush({ requestToken: 'fresh' });
      await settle();
      const retried = http.expectOne('/bff/sign-in');
      expect(retried.request.headers.get(ANTIFORGERY_HEADER)).toBe('fresh');
      retried.flush({});

      await expectAsync(answer).toBeResolved();
    });
  });

  describe('SessionService', () => {
    it('reads the session, and a failed check is degraded rather than signed out', async () => {
      const session = TestBed.inject(SessionService);

      const first = session.refresh();
      http.expectOne('/bff/session').flush({ authenticated: true, displayName: 'Sam' });
      await first;
      expect(session.session()).toEqual({ status: 'signed-in', displayName: 'Sam' });

      const second = session.refresh();
      http.expectOne('/bff/session').error(new ProgressEvent('error'));
      await second;
      expect(session.session().status).toBe('degraded');
    });

    it('signs in, keeps the request token the sign-in returned, and signs out', async () => {
      const session = TestBed.inject(SessionService);
      const antiforgery = TestBed.inject(AntiforgeryService);
      antiforgery.setToken('anonymous');

      const signingIn = session.signIn('sam@example.com', 'correct horse battery');
      await settle();
      const request = http.expectOne('/bff/sign-in');
      expect(request.request.body).toEqual({ email: 'sam@example.com', password: 'correct horse battery' });
      request.flush({ authenticated: true, displayName: 'Sam', requestToken: 'signed-in-token' });

      expect((await signingIn).ok).toBeTrue();
      expect(session.session()).toEqual({ status: 'signed-in', displayName: 'Sam' });
      expect(await antiforgery.getToken()).toBe('signed-in-token');

      const signingOut = session.signOut();
      await settle();
      http.expectOne('/bff/sign-out').flush(null, { status: 204, statusText: 'No Content' });
      await signingOut;
      expect(session.session().status).toBe('signed-out');
    });

    it('returns the problem of a refused sign-in and stays signed out', async () => {
      const session = TestBed.inject(SessionService);
      TestBed.inject(AntiforgeryService).setToken('anonymous');

      const signingIn = session.signIn('sam@example.com', 'wrong');
      await settle();
      http
        .expectOne('/bff/sign-in')
        .flush(
          { code: 'account.signin.failed', title: 'That email and password did not match.', retry: 'none' },
          { status: 400, statusText: 'Bad Request' },
        );

      const outcome = await signingIn;
      expect(outcome.ok).toBeFalse();
      expect(outcome.ok ? '' : outcome.problem.code).toBe('account.signin.failed');
      expect(session.session().status).toBe('checking');
    });
  });

  describe('the guards', () => {
    const run = (guard: typeof signedInGuard, url = '/account/password') =>
      TestBed.runInInjectionContext(() =>
        guard({} as ActivatedRouteSnapshot, { url } as RouterStateSnapshot),
      ) as Promise<boolean | UrlTree>;

    it('sends a visitor without a session to sign in, carrying where they were going', async () => {
      const result = run(signedInGuard);
      http.expectOne('/bff/session').flush({ authenticated: false, displayName: null });

      const tree = (await result) as UrlTree;
      expect(TestBed.inject(Router).serializeUrl(tree)).toBe('/account/sign-in?returnUrl=%2Faccount%2Fpassword');
    });

    it('lets a signed-in account through, and keeps it off the sign-in page', async () => {
      const allowed = run(signedInGuard);
      http.expectOne('/bff/session').flush({ authenticated: true, displayName: 'Sam' });
      expect(await allowed).toBeTrue();

      const sentOn = (await run(signedOutGuard)) as UrlTree;
      expect(TestBed.inject(Router).serializeUrl(sentOn)).toBe('/');
    });
  });

  it('returns only to a page inside the app', () => {
    expect(safeReturnUrl('/account/password')).toBe('/');
    expect(safeReturnUrl('/pantry?view=fridge')).toBe('/pantry?view=fridge');
    expect(safeReturnUrl('//evil.example')).toBe('/');
    expect(safeReturnUrl('/\\evil.example')).toBe('/');
    expect(safeReturnUrl('https://evil.example')).toBe('/');
    expect(safeReturnUrl(null)).toBe('/');
    expect(safeReturnUrl('/pantry#fridge')).toBe('/pantry#fridge');
    expect(safeReturnUrl('/pantry\\..\\evil')).toBe('/');
    expect(safeReturnUrl('/javascript:alert(1)')).toBe('/');
    expect(safeReturnUrl('/pantry\nLocation: x')).toBe('/');
  });

  it('decodes a problem, and fills what the body lacks from the status', () => {
    const refused = decodeProblem(400, {
      code: 'account.registration.invalid',
      title: 'Check the highlighted fields.',
      retry: 'none',
      errors: { email: ['Enter an email address like name@example.com.'], password: [42] },
    });
    expect(refused.fieldErrors).toEqual({ email: ['Enter an email address like name@example.com.'] });

    const limited = decodeProblem(429, null);
    expect(limited.code).toBe('rate_limited');
    expect(limited.title).toContain('Wait a minute');
    expect(limited.retry).toBe('none');
  });
});
