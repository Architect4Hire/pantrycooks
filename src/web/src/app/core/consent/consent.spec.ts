import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';

import { ConsentPolicy } from '../../models/consent.models';
import { ConsentBannerComponent } from './consent-banner.component';
import { CONSENT_COOKIE, ConsentService, consentCookieValue, readConsentCookie } from './consent.service';

const settle = () => new Promise((resolve) => setTimeout(resolve));

const POLICY: ConsentPolicy = {
  purposes: [
    {
      key: 'analytics',
      version: 1,
      askedBy: 'banner',
      label: 'Measure how PantryCooks is used',
      description: 'Count it.',
    },
    {
      key: 'personalization',
      version: 1,
      askedBy: 'banner',
      label: 'Recipes picked for you',
      description: 'Pick recipes.',
    },
    { key: 'sensitive-preferences', version: 1, askedBy: 'preferences', label: 'Keep diets', description: 'Keep.' },
  ],
};

const unset = (purpose: string) => ({ purpose, version: 1, state: 'unset', decidedAt: null });

function clearCookie(): void {
  document.cookie = `${CONSENT_COOKIE}=; Path=/; Max-Age=0`;
}

function setCookie(answers: Record<string, boolean>): void {
  document.cookie = `${CONSENT_COOKIE}=${consentCookieValue(new Map(Object.entries(answers)))}; Path=/`;
}

describe('the consent cookie (RP.0.8)', () => {
  it('reads answers keyed by purpose and version, and ignores anything else', () => {
    const cookie = `other=1; ${CONSENT_COOKIE}=${consentCookieValue(
      new Map([
        ['analytics.1', true],
        ['personalization.2', false],
      ]),
    )}`;

    expect([...readConsentCookie(cookie)]).toEqual([
      ['analytics.1', true],
      ['personalization.2', false],
    ]);
    expect(readConsentCookie(`${CONSENT_COOKIE}=analytics.1%3Dmaybe%26BAD%3Dy`).size).toBe(0);
    expect(readConsentCookie(`${CONSENT_COOKIE}=%E0%A4%A`).size).toBe(0);
  });
});

@Component({ imports: [ConsentBannerComponent], template: '<pc-consent-banner />' })
class HostComponent {}

describe('the consent banner (RP.0.8)', () => {
  let http: HttpTestingController;

  const host = () => fixture.nativeElement as HTMLElement;
  const text = () => host().textContent?.replace(/\s+/g, ' ') ?? '';
  const button = (words: string) =>
    [...host().querySelectorAll<HTMLButtonElement>('button')].find(
      (candidate) => candidate.textContent?.trim() === words,
    );
  let fixture: ReturnType<typeof TestBed.createComponent<HostComponent>>;

  const render = async () => {
    await settle();
    fixture.detectChanges();
    await fixture.whenStable();
    await settle();
    fixture.detectChanges();
  };

  /** Starts consent as the app root does, answering the policy and the session. */
  async function start(signedIn: boolean): Promise<void> {
    fixture = TestBed.createComponent(HostComponent);
    fixture.detectChanges();
    TestBed.inject(ConsentService).start();
    await settle();
    http.expectOne('/api/v1/account/consent-policy').flush(POLICY);
    http.expectOne('/bff/session').flush({ authenticated: signedIn, displayName: signedIn ? 'Sam' : null });
    await render();
  }

  beforeEach(() => {
    clearCookie();
    TestBed.configureTestingModule({
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
    });
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => {
    http.verify();
    clearCookie();
    document.documentElement.style.scrollPaddingBottom = '';
  });

  it('asks a visitor once, with saying no as easy as saying yes, and draws nothing before it knows', async () => {
    fixture = TestBed.createComponent(HostComponent);
    fixture.detectChanges();
    expect(host().querySelector('pc-consent-bar')).toBeNull();

    TestBed.inject(ConsentService).start();
    await settle();
    http.expectOne('/api/v1/account/consent-policy').flush(POLICY);
    http.expectOne('/bff/session').flush({ authenticated: false, displayName: null });
    await render();

    expect(host().querySelector('pc-consent-bar')?.getAttribute('role')).toBe('region');
    expect(text()).toContain('Measure how PantryCooks is used');
    expect(text()).toContain('Recipes picked for you');
    expect(text()).not.toContain('Keep diets');
    expect(button('Accept all')).toBeDefined();
    expect(button('Reject all')).toBeDefined();
    expect(button('Accept all')!.className).toBe(button('Reject all')!.className);
    // In the bar's own actions row, after its words, not mixed in with them.
    expect(button('Accept all')!.closest('.actions')).not.toBeNull();
    expect(button('Accept all')!.closest('.body')).toBeNull();
  });

  it('remembers a visitor’s no in this browser only, and goes', async () => {
    await start(false);

    button('Reject all')!.click();
    await render();

    expect([...readConsentCookie(document.cookie)]).toEqual([
      ['analytics.1', false],
      ['personalization.1', false],
    ]);
    expect(host().querySelector('pc-consent-bar')).toBeNull();
    http.expectNone('/api/v1/me/consent');
  });

  it('lets a visitor choose, with every switch starting off', async () => {
    await start(false);

    button('Choose')!.click();
    await render();
    const switches = [...host().querySelectorAll<HTMLButtonElement>('pc-switch [role="switch"]')];
    expect(switches.map((control) => control.getAttribute('aria-checked'))).toEqual(['false', 'false']);

    switches[0].click();
    await render();
    button('Save my choices')!.click();
    await render();

    expect(readConsentCookie(document.cookie).get('analytics.1')).toBeTrue();
    expect(readConsentCookie(document.cookie).get('personalization.1')).toBeFalse();
    expect(host().querySelector('pc-consent-bar')).toBeNull();
  });

  it('does not ask a browser that has answered the current words', async () => {
    setCookie({ 'analytics.1': true, 'personalization.1': false });
    await start(false);

    expect(host().querySelector('pc-consent-bar')).toBeNull();
    expect(TestBed.inject(ConsentService).granted('analytics')).toBeTrue();
    expect(TestBed.inject(ConsentService).granted('personalization')).toBeFalse();
  });

  it('asks again when a purpose’s words have changed since it was answered', async () => {
    setCookie({ 'analytics.1': true, 'personalization.0': true });
    await start(false);

    expect(host().querySelector('pc-consent-bar')).not.toBeNull();
    expect(TestBed.inject(ConsentService).granted('personalization')).toBeFalse();
  });

  it('refuses to report a decision it had nothing to record as saved', async () => {
    fixture = TestBed.createComponent(HostComponent);
    TestBed.inject(ConsentService).start();
    await settle();
    http.expectOne('/api/v1/account/consent-policy').flush({}, { status: 503, statusText: 'Unavailable' });
    http.expectOne('/bff/session').flush({ authenticated: true, displayName: 'Sam' });
    await settle();

    const outcome = await TestBed.inject(ConsentService).decide({ analytics: true }, 'settings');

    expect(outcome.ok).toBeFalse();
    http.expectNone('/api/v1/me/consent');
  });

  it('records a signed-in person’s answer on the account, from the banner', async () => {
    await start(true);
    http
      .expectOne('/api/v1/me/consent')
      .flush({ purposes: [unset('analytics'), unset('personalization'), unset('sensitive-preferences')] });
    await render();

    button('Accept all')!.click();
    await settle();
    const recorded = http.expectOne((request) => request.method === 'PUT' && request.url === '/api/v1/me/consent');
    expect(recorded.request.body).toEqual({
      source: 'banner',
      decisions: [
        { purpose: 'analytics', version: 1, granted: true },
        { purpose: 'personalization', version: 1, granted: true },
      ],
    });
    recorded.flush({ purposes: [] });
    await render();

    expect(host().querySelector('pc-consent-bar')).toBeNull();
  });

  it('at sign-in, gives the account this visit’s answer where it has none, and takes the account’s where it has', async () => {
    setCookie({ 'analytics.1': true, 'personalization.1': true });
    await start(true);

    http.expectOne('/api/v1/me/consent').flush({
      purposes: [
        unset('analytics'),
        { purpose: 'personalization', version: 1, state: 'denied', decidedAt: '2026-11-30T09:00:00Z' },
        unset('sensitive-preferences'),
      ],
    });
    await settle();

    const carried = http.expectOne((request) => request.method === 'PUT');
    expect(carried.request.body).toEqual({
      source: 'visit',
      decisions: [{ purpose: 'analytics', version: 1, granted: true }],
    });
    carried.flush({ purposes: [] });
    await render();

    expect(readConsentCookie(document.cookie).get('personalization.1')).toBeFalse();
    expect(readConsentCookie(document.cookie).get('analytics.1')).toBeTrue();
  });
});
