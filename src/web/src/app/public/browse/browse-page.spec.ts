import { RESPONSE_INIT, PLATFORM_ID } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { ActivatedRouteSnapshot, RouterStateSnapshot, provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';

import { NO_ANSWER, Outcome } from '../../models/account.models';
import { HubDirectory, decodeHubDirectory } from '../../models/hub.models';
import { HubApiService } from '../../services/hub-api.service';
import { BrowsePageComponent } from './browse-page.component';
import { BrowseOutcome, browsePageResolver } from './browse-page.resolver';

const hub = (kind: string, key: string, name: string, recipeCount: number) => ({
  kind,
  key,
  name,
  heading: `${name} recipes`,
  recipeCount,
  lastModified: recipeCount > 0 ? '2026-12-10T08:00:00+00:00' : null,
});

const wire = () => ({
  computedAt: '2026-12-12T09:00:00+00:00',
  groups: [
    {
      kind: 'cuisines',
      heading: 'By cuisine',
      lede: 'Where a dish comes from, as our editors tag it.',
      hubs: [hub('cuisines', 'indian', 'Indian', 9), hub('cuisines', 'italian', 'Italian', 142)],
    },
    {
      kind: 'ingredients',
      heading: 'By main ingredient',
      lede: 'What a dish is mostly made of.',
      hubs: [hub('ingredients', 'chicken', 'Chicken', 1), hub('ingredients', 'tofu-tempeh', 'Tofu and tempeh', 0)],
    },
    { kind: 'occasions', heading: 'By occasion', lede: 'A reason to cook.', hubs: [] },
  ],
});

const directory = (): HubDirectory => {
  const decoded = decodeHubDirectory(wire());
  if (!decoded) throw new Error('The fixture no longer decodes.');
  return decoded;
};

describe('browsePageResolver', () => {
  let answer: Outcome<HubDirectory>;
  let response: ResponseInit;

  function resolve() {
    response = { status: 200, headers: new Headers() };
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        { provide: PLATFORM_ID, useValue: 'server' },
        { provide: RESPONSE_INIT, useValue: response },
        { provide: HubApiService, useValue: { directory: () => Promise.resolve(answer) } },
      ],
    });
    return TestBed.runInInjectionContext(() =>
      browsePageResolver({} as ActivatedRouteSnapshot, {} as RouterStateSnapshot),
    ) as Promise<BrowseOutcome>;
  }

  it('reads every hub and answers 200', async () => {
    answer = { ok: true, value: directory() };
    expect((await resolve()).kind).toBe('ready');
    expect(response.status).toBe(200);
  });

  it('answers a Search that did not answer with 503 and Retry-After, and still a page', async () => {
    answer = { ok: false, problem: NO_ANSWER };
    expect((await resolve()).kind).toBe('unavailable');
    expect(response.status).toBe(503);
    expect((response.headers as Headers).get('Retry-After')).toBe('120');
  });
});

describe('BrowsePageComponent', () => {
  let outcome: BrowseOutcome;
  let harness: RouterTestingHarness;

  async function open(): Promise<HTMLElement> {
    TestBed.configureTestingModule({
      providers: [
        provideRouter([
          { path: 'browse', component: BrowsePageComponent, resolve: { browse: () => outcome } },
          { path: 'cuisines/:key', children: [] },
          { path: 'ingredients/:key', children: [] },
        ]),
      ],
    });
    harness = await RouterTestingHarness.create();
    await harness.navigateByUrl('/browse');
    harness.fixture.detectChanges();
    return harness.routeNativeElement!;
  }

  const text = (el: Element | null) => el?.textContent?.replace(/\s+/g, ' ').trim() ?? '';

  afterEach(() => harness?.fixture.destroy());

  it('lists every kind in the server’s order, each hub a link read with its count', async () => {
    outcome = { kind: 'ready', directory: directory() };
    const el = await open();

    expect(text(el.querySelector('h1'))).toBe('Browse recipes');
    expect([...el.querySelectorAll('pc-list-shell h2')].map((h) => text(h))).toEqual([
      'By cuisine',
      'By main ingredient',
      'By occasion',
    ]);

    const links = [...el.querySelectorAll('.hubs a')] as HTMLAnchorElement[];
    expect(links.map((a) => a.getAttribute('href'))).toEqual([
      '/cuisines/indian',
      '/cuisines/italian',
      '/ingredients/chicken',
    ]);
    expect(text(links[0])).toBe('Indian · 9 recipes');
    expect(text(links[2])).toBe('Chicken · 1 recipe');
  });

  it('says a category waiting for its first recipe without linking to it', async () => {
    outcome = { kind: 'ready', directory: directory() };
    const el = await open();

    // It is a page that asks crawlers to leave and has nothing on it for a cook yet (PC-215).
    const waiting = el.querySelector('.waiting');
    expect(text(waiting)).toBe('Tofu and tempeh · 0 recipes');
    expect(el.querySelector('a[href="/ingredients/tofu-tempeh"]')).toBeNull();
  });

  it('says a kind with nothing in it is empty rather than leaving it out', async () => {
    outcome = { kind: 'ready', directory: directory() };
    const el = await open();

    const shells = [...el.querySelectorAll('pc-list-shell')];
    expect(text(shells[2])).toContain('None yet.');

    // Its sentence sits above the shell, so a group with no hubs still says what it is.
    expect([...el.querySelectorAll('.group-lede')].map((p) => text(p))).toEqual([
      'Where a dish comes from, as our editors tag it.',
      'What a dish is mostly made of.',
      'A reason to cook.',
    ]);
  });

  it('writes its canonical URL and says so when Search did not answer', async () => {
    outcome = { kind: 'ready', directory: directory() };
    await open();
    expect(document.head.querySelector('link[rel="canonical"]')?.getAttribute('href')).toBe(
      `${document.location.origin}/browse`,
    );

    harness.fixture.destroy();
    TestBed.resetTestingModule();
    outcome = { kind: 'unavailable' };
    const el = await open();
    expect(text(el.querySelector('pc-list-shell'))).toContain('aren’t loading just now');
    expect(el.querySelector('a[href="/browse"]')).toBeTruthy();
    expect(document.head.querySelector('meta[name="robots"]')?.getAttribute('content')).toBe('noindex');
  });
});
