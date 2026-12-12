import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { Routes, provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';

import { SessionService, SessionState } from '../../services/session.service';
import { SiteFrameComponent } from './site-frame.component';

@Component({ template: '<p>The page.</p>' })
class PageComponent {}

const pages: Routes = [
  { path: '', component: PageComponent },
  { path: 'reading', data: { pageWidth: 'reading' }, component: PageComponent },
  { path: 'pantry', data: { pageWidth: 'wide', tone: 'basil' }, component: PageComponent },
  // A width that is not one of the three steps, and a tone that is not an area's, are ignored.
  { path: 'odd', data: { pageWidth: 'huge', tone: 'pink' }, component: PageComponent },
  // An account door: the page beside a photograph. A door that is not one of the four is ignored.
  { path: 'door', data: { pageWidth: 'reading', door: 'sign-in' }, component: PageComponent },
  { path: 'lobby', data: { door: 'lobby' }, component: PageComponent },
  // A full-screen flow (RP.2.3): cook mode.
  { path: 'cook', data: { frame: 'focus', tone: 'tomato' }, component: PageComponent },
  // The deepest route that names a width wins over its parent's.
  {
    path: 'account',
    data: { pageWidth: 'reading' },
    children: [
      { path: 'sign-in', component: PageComponent },
      { path: 'wide', data: { pageWidth: 'wide' }, component: PageComponent },
    ],
  },
];

describe('the site frame', () => {
  let state: ReturnType<typeof signal<SessionState>>;
  let harness: RouterTestingHarness;

  const root = () => harness.fixture.nativeElement as HTMLElement;
  const frame = () => root().querySelector('pc-site-frame') as HTMLElement;
  const main = () => frame().querySelector('main') as HTMLElement;
  const bar = () => (frame().querySelector('pc-site-header') as HTMLElement).textContent?.replace(/\s+/g, ' ') ?? '';

  async function open(half: 'public' | 'app', url: string, session: SessionState = { status: 'signed-out' }) {
    state = signal<SessionState>(session);
    TestBed.configureTestingModule({
      providers: [
        provideRouter([{ path: '', component: SiteFrameComponent, data: { half }, children: pages }]),
        {
          provide: SessionService,
          useValue: { session: state.asReadonly(), ensureChecked: () => Promise.resolve() },
        },
      ],
    });
    harness = await RouterTestingHarness.create();
    await harness.navigateByUrl(url);
    harness.detectChanges();
  }

  describe('in the app', () => {
    it('frames every page at the standard width unless its route asks for another', async () => {
      await open('app', '/');
      expect(frame().getAttribute('data-page-width')).toBe('standard');

      await harness.navigateByUrl('/reading');
      harness.detectChanges();
      expect(frame().getAttribute('data-page-width')).toBe('reading');

      await harness.navigateByUrl('/pantry');
      harness.detectChanges();
      expect(frame().getAttribute('data-page-width')).toBe('wide');
    });

    it('lets the deepest route that names a width decide, and ignores a width that is not a step', async () => {
      await open('app', '/account/sign-in');
      expect(frame().getAttribute('data-page-width')).toBe('reading');

      await harness.navigateByUrl('/account/wide');
      harness.detectChanges();
      expect(frame().getAttribute('data-page-width')).toBe('wide');

      await harness.navigateByUrl('/odd');
      harness.detectChanges();
      expect(frame().getAttribute('data-page-width')).toBe('standard');
    });

    it("sets an area's tone from its route, and no tone that is not an area's", async () => {
      await open('app', '/pantry');
      expect(main().getAttribute('data-pc-tone')).toBe('basil');

      await harness.navigateByUrl('/odd');
      harness.detectChanges();
      expect(main().hasAttribute('data-pc-tone')).toBeFalse();
    });

    it('holds the page in one main landmark, after the header and before the footer', async () => {
      await open('app', '/');
      expect(root().querySelectorAll('main').length).toBe(1);
      expect(main().textContent).toContain('The page.');
      const order = [...frame().children].map((child) => child.tagName.toLowerCase());
      expect(order.indexOf('pc-site-header')).toBeLessThan(order.indexOf('main'));
      expect(order.indexOf('main')).toBeLessThan(order.indexOf('pc-site-footer'));
    });

    it('names the cook who is signed in, and offers sign-in to anyone who is not', async () => {
      await open('app', '/', { status: 'signed-in', displayName: 'Sam Cook' });
      expect(bar()).toContain('Signed in as Sam Cook');
      expect(bar()).not.toContain('Sign in');

      state.set({ status: 'signed-out' });
      harness.detectChanges();
      expect(bar()).toContain('Sign in');
    });

    it('says nothing about the account while the app is still asking', async () => {
      await open('app', '/', { status: 'checking' });
      expect(bar()).not.toContain('Sign in');
      expect(bar()).not.toContain('Signed in as');
    });

    it('does not offer sign-in again on the sign-in page itself', async () => {
      await open('app', '/account/sign-in');
      expect(bar()).not.toContain('Sign in');
    });

    it("carries the loading bar on the header's edge, idle once the page has arrived", async () => {
      await open('app', '/');
      const loading = frame().querySelector('pc-site-header pc-loading-bar') as HTMLElement;
      expect(loading).toBeTruthy();
      expect(loading.hasAttribute('data-shown')).toBeFalse();
    });

    it('takes a keyboard past the header to the page', async () => {
      await open('app', '/');
      const skip = frame().querySelector<HTMLAnchorElement>('.pc-skip-link')!;
      expect(skip.textContent?.trim()).toBe('Skip to content');
      const followed = !skip.dispatchEvent(new MouseEvent('click', { cancelable: true }));
      expect(followed).toBeTrue();
      expect(document.activeElement).toBe(main());
    });
  });

  describe('in a full-screen flow (RP.2.3)', () => {
    for (const half of ['public', 'app'] as const) {
      it(`draws the page alone, with no header, footer or skip link, in its tone, in the ${half} half`, async () => {
        await open(half, '/cook');
        expect(frame().getAttribute('data-frame')).toBe('focus');
        expect(frame().querySelector('pc-site-header')).toBeNull();
        expect(frame().querySelector('pc-site-footer')).toBeNull();
        expect(frame().querySelector('.pc-skip-link')).toBeNull();
        expect(main().getAttribute('data-pc-tone')).toBe('tomato');
        expect(main().textContent).toContain('The page.');
      });
    }

    it('brings the header and footer back, and no tone, on a public page after it', async () => {
      await open('public', '/cook');
      await harness.navigateByUrl('/');
      harness.detectChanges();
      expect(frame().querySelector('pc-site-header')).not.toBeNull();
      expect(frame().querySelector('pc-site-footer')).not.toBeNull();
      expect(main().getAttribute('data-pc-tone')).toBeNull();
    });
  });

  describe('at an account door', () => {
    const story = () => frame().querySelector('aside') as HTMLElement | null;

    it('draws the page beside its photograph, with no header, footer or skip link', async () => {
      await open('app', '/door');
      expect(frame().getAttribute('data-frame')).toBe('door');
      expect(frame().querySelector('pc-site-header')).toBeNull();
      expect(frame().querySelector('pc-site-footer')).toBeNull();
      expect(frame().querySelector('.pc-skip-link')).toBeNull();
      expect(root().querySelectorAll('main').length).toBe(1);
      expect(main().textContent).toContain('The page.');
    });

    it('puts the page first in the document and the photograph after it, as decoration', async () => {
      await open('app', '/door');
      const order = [...frame().children].map((child) => child.tagName.toLowerCase());
      expect(order.indexOf('main')).toBeLessThan(order.indexOf('aside'));
      expect(story()!.getAttribute('aria-label')).toBe('About PantryCooks');
      const photo = story()!.querySelector('img') as HTMLImageElement;
      expect(photo.getAttribute('alt')).toBe('');
      expect(photo.getAttribute('width')).toBe('640');
      expect(photo.getAttribute('height')).toBe('960');
      expect(photo.getAttribute('data-photo')).toBe('3');
      expect(story()!.querySelector('a, button, input')).toBeNull();
    });

    it('links the logo home with a document load, named for where it goes', async () => {
      await open('app', '/door');
      const brand = main().querySelector('a.pc-door-brand') as HTMLAnchorElement;
      expect(brand.getAttribute('href')).toBe('/');
      expect(brand.querySelector('img')!.getAttribute('alt')).toBe('PantryCooks home');
    });

    it('brings the header and footer back on the next page that is not a door', async () => {
      await open('app', '/door');
      await harness.navigateByUrl('/');
      harness.detectChanges();
      expect(frame().hasAttribute('data-frame')).toBeFalse();
      expect(frame().querySelector('pc-site-header')).toBeTruthy();
      expect(frame().querySelector('pc-site-footer')).toBeTruthy();
      expect(story()).toBeNull();
      expect(main().textContent).toContain('The page.');
    });

    it('ignores a door that is not one of the four', async () => {
      await open('app', '/lobby');
      expect(frame().hasAttribute('data-frame')).toBeFalse();
      expect(story()).toBeNull();
    });

    it('is never drawn on a public page', async () => {
      await open('public', '/door');
      expect(frame().hasAttribute('data-frame')).toBeFalse();
      expect(story()).toBeNull();
      expect(frame().querySelector('pc-site-header')).toBeTruthy();
    });
  });

  describe('on a public page', () => {
    it('frames nothing itself, so each section frames its own band', async () => {
      await open('public', '/reading');
      expect(frame().hasAttribute('data-page-width')).toBeFalse();
      expect(frame().querySelector('.pc-page')).toBeNull();
      expect(main().hasAttribute('data-pc-tone')).toBeFalse();
    });

    it('renders "Sign in" until the browser knows who is there, as the server must', async () => {
      await open('public', '/', { status: 'checking' });
      expect(bar()).toContain('Sign in');

      state.set({ status: 'signed-in', displayName: 'Sam Cook' });
      harness.detectChanges();
      expect(bar()).toContain('Signed in as Sam Cook');
    });

    it('links across to the app with a full load, since the app has its own base href', async () => {
      await open('public', '/');
      const signIn = [...frame().querySelectorAll<HTMLAnchorElement>('pc-site-header a')].find(
        (link) => link.textContent?.trim() === 'Sign in',
      );
      expect(signIn?.getAttribute('href')).toBe('/app/account/sign-in');
    });
  });
});
