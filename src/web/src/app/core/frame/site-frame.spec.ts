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

    it('takes a keyboard past the header to the page', async () => {
      await open('app', '/');
      const skip = frame().querySelector<HTMLAnchorElement>('.pc-skip-link')!;
      expect(skip.textContent?.trim()).toBe('Skip to content');
      const followed = !skip.dispatchEvent(new MouseEvent('click', { cancelable: true }));
      expect(followed).toBeTrue();
      expect(document.activeElement).toBe(main());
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
