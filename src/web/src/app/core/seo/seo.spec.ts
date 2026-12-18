import { DOCUMENT } from '@angular/common';
import { CSP_NONCE, Component, REQUEST, REQUEST_CONTEXT, TransferState } from '@angular/core';
import { TestBed } from '@angular/core/testing';

import { PUBLIC_ORIGIN_KEY, injectPublicOrigin } from '../public-origin';
import { canonicalUrl } from './canonical';
import { PageHead, STRUCTURED_DATA_ID } from './page-head';
import {
  SITEMAP_URL_LIMIT,
  cleanPublicPath,
  decodeRecipeSitemapIndex,
  decodeRecipeSitemapPage,
  escapeXml,
  decodeSitemapHubs,
  articlesSitemapXml,
  decodeArticleSitemap,
  pagesSitemapXml,
  recipeSitemapPageOf,
  recipesSitemapXml,
  robotsTxt,
  sitemapIndexXml,
  urlSetXml,
} from './sitemap';
import { articleStructuredData, videoStructuredData } from './structured-data';

const ORIGIN = 'https://pantrycooks.example';

describe('canonicalUrl', () => {
  it('is the page’s own path on the canonical origin, with no query string or fragment', () => {
    expect(canonicalUrl('/recipes/traybake', ORIGIN)).toBe(`${ORIGIN}/recipes/traybake`);
    expect(canonicalUrl('/recipes/traybake?utm_source=x#step-2', ORIGIN)).toBe(`${ORIGIN}/recipes/traybake`);
    expect(canonicalUrl('/', ORIGIN)).toBe(`${ORIGIN}/`);
  });

  it('is a syndicated recipe’s source when the service answers one, and only an https one', () => {
    const source = 'https://pantrypress.example/maya/lemon-traybake';
    expect(canonicalUrl('/recipes/lemon-traybake', ORIGIN, source)).toBe(source);
    // Anything but an absolute https URL is not trusted to point a crawler away from the page.
    expect(canonicalUrl('/recipes/x', ORIGIN, 'http://pantrypress.example/x')).toBe(`${ORIGIN}/recipes/x`);
    expect(canonicalUrl('/recipes/x', ORIGIN, 'javascript:alert(1)')).toBe(`${ORIGIN}/recipes/x`);
    expect(canonicalUrl('/recipes/x', ORIGIN, 'not a url')).toBe(`${ORIGIN}/recipes/x`);
  });
});

describe('robotsTxt', () => {
  it('asks every crawler to stay out of a deployment that has not opted in to indexing', () => {
    expect(robotsTxt(false, ORIGIN)).toBe('User-agent: *\nDisallow: /\n');
  });

  it('opted in, keeps crawlers out of the app, the APIs, the session and the showcase, and names the sitemap', () => {
    const robots = robotsTxt(true, ORIGIN);
    expect(robots).toContain('User-agent: *\n');
    for (const path of ['/app/', '/api/', '/bff/', '/design-system']) expect(robots).toContain(`Disallow: ${path}\n`);
    expect(robots).not.toContain('Disallow: /\n');
    expect(robots).toContain(`Sitemap: ${ORIGIN}/sitemap.xml`);
  });
});

describe('sitemaps', () => {
  const index = {
    pageSize: 50000,
    pages: [
      { page: 1, lastModified: '2026-12-01T10:00:00.000Z' },
      { page: 2, lastModified: '2026-12-09T08:30:00.000Z' },
    ],
  };

  it('indexes the pages’ sitemap and each page of the recipes’, with its latest change', () => {
    const xml = sitemapIndexXml(ORIGIN, index);
    expect(xml.startsWith('<?xml version="1.0" encoding="UTF-8"?>\n<sitemapindex ')).toBeTrue();
    expect(xml).toContain('xmlns="http://www.sitemaps.org/schemas/sitemap/0.9"');
    expect(xml).toContain(`<sitemap><loc>${ORIGIN}/sitemaps/pages.xml</loc></sitemap>`);
    expect(xml).toContain(
      `<sitemap><loc>${ORIGIN}/sitemaps/recipes-2.xml</loc><lastmod>2026-12-09T08:30:00.000Z</lastmod></sitemap>`,
    );
    // A site with no recipes yet still has its pages' sitemap, and says nothing false about recipes.
    expect(sitemapIndexXml(ORIGIN, { pageSize: 50000, pages: [] })).not.toContain('recipes-');
  });

  it('names the articles’ file only where there are articles to list (ED-02, RP.4.4)', () => {
    const recipes = { pageSize: 50000, pages: [] };
    const articles = { entries: [{ slug: 'braising-explained', lastModified: '2026-12-11T09:00:00.000Z' }] };

    expect(sitemapIndexXml(ORIGIN, recipes, articles)).toContain(
      `<sitemap><loc>${ORIGIN}/sitemaps/articles.xml</loc><lastmod>2026-12-11T09:00:00.000Z</lastmod></sitemap>`,
    );

    // A site with no articles has no empty file in its index, and an Editorial that did not answer costs the file
    // its place rather than sending a crawler to a dead end.
    expect(sitemapIndexXml(ORIGIN, recipes, { entries: [] })).not.toContain('articles.xml');
    expect(sitemapIndexXml(ORIGIN, recipes, null)).not.toContain('articles.xml');
  });

  it('lists each article at its canonical URL with its last change', () => {
    const xml = articlesSitemapXml(ORIGIN, {
      entries: [{ slug: 'braising-explained', lastModified: '2026-12-11T09:00:00.000Z' }],
    });

    expect(xml).toContain(
      `<url><loc>${ORIGIN}/articles/braising-explained</loc><lastmod>2026-12-11T09:00:00.000Z</lastmod></url>`,
    );
  });

  it('reads Editorial’s articles and leaves out a row it cannot read', () => {
    const read = decodeArticleSitemap({
      entries: [
        { slug: 'braising-explained', lastModified: '2026-12-11T09:00:00Z' },
        { slug: 'Not A Slug', lastModified: '2026-12-11T09:00:00Z' },
        { slug: 'no-instant', lastModified: 'whenever' },
      ],
    });

    // One unreadable row must not take every article out of the index.
    expect(read?.entries.map((entry) => entry.slug)).toEqual(['braising-explained']);
    expect(decodeArticleSitemap({})).toBeNull();
  });

  it('lists each recipe at its canonical URL with its last change, and the home page in the pages’ sitemap', () => {
    const xml = recipesSitemapXml(ORIGIN, {
      page: 1,
      entries: [{ slug: 'lemony-traybake', lastModified: '2026-12-01T10:00:00.000Z' }],
    });
    expect(xml).toContain(
      `<url><loc>${ORIGIN}/recipes/lemony-traybake</loc><lastmod>2026-12-01T10:00:00.000Z</lastmod></url>`,
    );
    expect(pagesSitemapXml(ORIGIN)).toContain(`<url><loc>${ORIGIN}/</loc></url>`);
  });

  it('lists the browse page and every hub that has recipes, and leaves out one that has none', () => {
    const xml = pagesSitemapXml(ORIGIN, [
      { kind: 'cuisines', key: 'italian', recipeCount: 142, lastModified: '2026-12-01T10:00:00.000Z' },
      { kind: 'ingredients', key: 'chicken', recipeCount: 3, lastModified: null },
      { kind: 'occasions', key: 'weeknight', recipeCount: 0, lastModified: null },
    ]);

    expect(xml).toContain(`<url><loc>${ORIGIN}/browse</loc></url>`);
    expect(xml).toContain(
      `<url><loc>${ORIGIN}/cuisines/italian</loc><lastmod>2026-12-01T10:00:00.000Z</lastmod></url>`,
    );
    expect(xml).toContain(`<url><loc>${ORIGIN}/ingredients/chicken</loc></url>`);

    // A hub with no recipes is its copy and nothing else, and asks crawlers to leave it (PC-215).
    expect(xml).not.toContain('/occasions/weeknight');
  });

  it('leaves out one hub it cannot write a URL for and keeps the rest of the sitemap', () => {
    const good = { kind: 'cuisines', key: 'italian', recipeCount: 1, lastModified: null };
    const groups = (hubs: unknown[]) => ({ computedAt: '2026-12-12T09:00:00Z', groups: [{ kind: 'cuisines', hubs }] });

    expect(decodeSitemapHubs(groups([good]))).toEqual([good]);

    // A kind this host serves no page for, a key no hub's address can carry, a count that is not one, and a date
    // that is not one: each is left out, and the hub beside it is still listed. Refusing the file over one of them
    // would take the home page out of the sitemap too (the review).
    for (const bad of [
      { kind: 'courses', key: 'dessert', recipeCount: 1, lastModified: null },
      { kind: 'cuisines', key: 'Italian', recipeCount: 1, lastModified: null },
      { kind: 'cuisines', key: 'greek', recipeCount: '1', lastModified: null },
      { kind: 'cuisines', key: 'greek', recipeCount: 1, lastModified: 'whenever' },
      'not a hub',
    ]) {
      expect(decodeSitemapHubs(groups([bad, good]))).toEqual([good]);
    }

    // A body that is not a hub list at all is still null: server.ts answers 503 rather than writing an empty file.
    expect(decodeSitemapHubs({ groups: 'cuisines' })).toBeNull();
    expect(decodeSitemapHubs({ computedAt: '2026-12-12T09:00:00Z', groups: [{ kind: 'cuisines' }] })).toBeNull();
  });

  it('escapes what XML gives a meaning to, and refuses more URLs than one file may hold', () => {
    expect(escapeXml(`a&b<c>d"e'f`)).toBe('a&amp;b&lt;c&gt;d&quot;e&apos;f');
    expect(urlSetXml([{ loc: `${ORIGIN}/?a=1&b=2` }])).toContain('<loc>https://pantrycooks.example/?a=1&amp;b=2</loc>');
    const tooMany = Array.from({ length: SITEMAP_URL_LIMIT + 1 }, () => ({ loc: ORIGIN }));
    expect(() => urlSetXml(tooMany)).toThrowError(RangeError);
  });

  it('reads a recipes page number from its file name, and nothing else', () => {
    expect(recipeSitemapPageOf('recipes-1.xml')).toBe(1);
    expect(recipeSitemapPageOf('recipes-12.xml')).toBe(12);
    for (const file of [
      'recipes-0.xml',
      'recipes-01.xml',
      'recipes--1.xml',
      'recipes-1.xml.gz',
      'pages.xml',
      'recipes-a.xml',
    ]) {
      expect(recipeSitemapPageOf(file)).withContext(file).toBeNull();
    }
  });

  it('decodes Recipes’ answers, writing each instant back as UTC, and refuses anything it cannot trust', () => {
    expect(
      decodeRecipeSitemapIndex({ pageSize: 50000, pages: [{ page: 1, lastModified: '2026-12-01T12:00:00+02:00' }] }),
    ).toEqual({ pageSize: 50000, pages: [{ page: 1, lastModified: '2026-12-01T10:00:00.000Z' }] });
    expect(decodeRecipeSitemapIndex({ pageSize: 0, pages: [] })).toBeNull();
    expect(decodeRecipeSitemapIndex({ pageSize: SITEMAP_URL_LIMIT + 1, pages: [] })).toBeNull();
    expect(decodeRecipeSitemapIndex({ pageSize: 2, pages: [{ page: 1, lastModified: 'yesterday' }] })).toBeNull();
    // Pages are 1 to n, in order: a gap, a repeat or a page 0 is not an index this host writes out.
    const at = (page: number) => ({ page, lastModified: '2026-12-01T10:00:00Z' });
    expect(decodeRecipeSitemapIndex({ pageSize: 2, pages: [at(1), at(3)] })).toBeNull();
    expect(decodeRecipeSitemapIndex({ pageSize: 2, pages: [at(1), at(1)] })).toBeNull();
    expect(decodeRecipeSitemapIndex({ pageSize: 2, pages: [at(0)] })).toBeNull();

    const entry = (slug: string) => ({ page: 1, entries: [{ slug, lastModified: '2026-12-01T10:00:00Z' }] });
    expect(decodeRecipeSitemapPage(entry('lemony-traybake'), 1)?.entries[0].slug).toBe('lemony-traybake');
    // Another page than the one asked for is not written out as this one.
    expect(decodeRecipeSitemapPage(entry('lemony-traybake'), 2)).toBeNull();
    // A slug that is not one Recipes writes never reaches a sitemap, whatever it would have spelled in the XML.
    for (const slug of ['Lemony', '../admin', 'a b', '<x>', '-x', '']) {
      expect(decodeRecipeSitemapPage(entry(slug), 1))
        .withContext(slug)
        .toBeNull();
    }
    expect(decodeRecipeSitemapPage({ page: 1, entries: 'none' }, 1)).toBeNull();
  });
});

describe('cleanPublicPath', () => {
  it('leaves a clean path alone', () => {
    for (const path of ['/', '/recipes/lemony-traybake', '/design-system']) {
      expect(cleanPublicPath(path)).withContext(path).toBeNull();
    }
  });

  it('takes off a trailing slash and puts a recipe’s slug in lower case, keeping the query', () => {
    expect(cleanPublicPath('/recipes/lemony-traybake/')).toBe('/recipes/lemony-traybake');
    expect(cleanPublicPath('/recipes/Lemony-Traybake')).toBe('/recipes/lemony-traybake');
    expect(cleanPublicPath('/recipes/Lemony-Traybake//', '?ref=a')).toBe('/recipes/lemony-traybake?ref=a');
    expect(cleanPublicPath('/design-system/')).toBe('/design-system');
  });

  it('puts a hub’s key in lower case too, so a hub has one address (RP.1.18)', () => {
    expect(cleanPublicPath('/cuisines/Italian')).toBe('/cuisines/italian');
    expect(cleanPublicPath('/ingredients/Tofu-Tempeh/')).toBe('/ingredients/tofu-tempeh');
    expect(cleanPublicPath('/occasions/thanksgiving')).toBeNull();
    expect(cleanPublicPath('/browse/')).toBe('/browse');
  });

  it('puts a contributor’s address in lower case, so a byline’s page has one address (ED-09, RP.4.3)', () => {
    // Editorial holds every slug lower case and refuses a capital outright, so without this a capitalised link to a
    // byline's page would 404 where a capitalised link to a recipe redirects.
    expect(cleanPublicPath('/contributors/Ana-Reyes')).toBe('/contributors/ana-reyes');
    expect(cleanPublicPath('/contributors/jo-fenwick/')).toBe('/contributors/jo-fenwick');
    expect(cleanPublicPath('/contributors/ana-reyes')).toBeNull();
  });

  it('puts an article’s address in lower case, so an article has one address (ED-02, RP.4.4)', () => {
    expect(cleanPublicPath('/articles/Braising-Explained')).toBe('/articles/braising-explained');
    expect(cleanPublicPath('/articles/braising-explained/')).toBe('/articles/braising-explained');
    expect(cleanPublicPath('/articles/braising-explained')).toBeNull();
  });

  it('never sends a visitor to another host', () => {
    expect(cleanPublicPath('//elsewhere.example/')).toBe('/elsewhere.example');
    expect(cleanPublicPath('///elsewhere.example')).toBe('/elsewhere.example');
    // A browser reads a backslash as a slash, so `/\host` would be a protocol-relative URL to it (the review).
    expect(cleanPublicPath('/\\elsewhere.example/')).toBe('/elsewhere.example');
    expect(cleanPublicPath('/\\/elsewhere.example')).toBe('/elsewhere.example');
    expect(cleanPublicPath('/recipes\\Traybake')).toBe('/recipes/traybake');
    for (const path of [
      '//elsewhere.example/',
      '/\\elsewhere.example/',
      '/\\\\elsewhere.example',
      '/%5Celsewhere.example',
    ]) {
      const target = cleanPublicPath(path) ?? path;
      expect(new URL(target, 'https://pantrycooks.example').host).withContext(path).toBe('pantrycooks.example');
    }
  });
});

describe('articleStructuredData', () => {
  it('is a schema.org Article of what Editorial answered, published by PantryCooks', () => {
    const data = articleStructuredData({
      url: `${ORIGIN}/articles/winter-soups`,
      origin: ORIGIN,
      headline: 'Six soups for a cold week',
      description: 'Warming, cheap and quick.',
      images: [`${ORIGIN}/api/v1/media/renditions/a-1600`],
      datePublished: '2026-12-01T10:00:00Z',
      dateModified: '2026-12-02T10:00:00Z',
      authors: [
        { kind: 'person', name: 'Sam Lee', url: `${ORIGIN}/profiles/sam` },
        { kind: 'organization', name: 'PantryCooks Test Kitchen' },
      ],
    });
    expect(data).toEqual({
      '@context': 'https://schema.org',
      '@type': 'Article',
      '@id': `${ORIGIN}/articles/winter-soups#article`,
      headline: 'Six soups for a cold week',
      url: `${ORIGIN}/articles/winter-soups`,
      mainEntityOfPage: `${ORIGIN}/articles/winter-soups`,
      datePublished: '2026-12-01T10:00:00Z',
      dateModified: '2026-12-02T10:00:00Z',
      description: 'Warming, cheap and quick.',
      image: [`${ORIGIN}/api/v1/media/renditions/a-1600`],
      publisher: { '@type': 'Organization', name: 'PantryCooks', url: `${ORIGIN}/` },
      author: [
        { '@type': 'Person', name: 'Sam Lee', url: `${ORIGIN}/profiles/sam` },
        { '@type': 'Organization', name: 'PantryCooks Test Kitchen' },
      ],
    });
  });

  it('leaves out what the article does not have rather than writing it empty', () => {
    const data = articleStructuredData({
      url: `${ORIGIN}/articles/a`,
      origin: ORIGIN,
      headline: 'A',
      images: [],
      datePublished: '2026-12-01T10:00:00Z',
      authors: [],
    });
    for (const key of ['description', 'image', 'dateModified', 'author'])
      expect(key in data)
        .withContext(key)
        .toBeFalse();
  });
});

describe('videoStructuredData', () => {
  const video = {
    name: 'Browning butter',
    description: 'How to tell when it is done.',
    thumbnailUrls: [`${ORIGIN}/api/v1/media/renditions/v-1280`],
    uploadDate: '2026-12-01T10:00:00Z',
    durationSeconds: 95,
    contentUrl: `${ORIGIN}/api/v1/media/streams/v/master.m3u8`,
    captions: [{ url: `${ORIGIN}/api/v1/media/captions/v-en.vtt`, language: 'en-US' }],
  };

  it('is a schema.org VideoObject with its captions and the server’s seconds as an ISO duration', () => {
    const data = videoStructuredData(video)!;
    expect(data['@type']).toBe('VideoObject');
    expect(data['duration']).toBe('PT95S');
    expect(data['caption']).toEqual([
      {
        '@type': 'MediaObject',
        contentUrl: `${ORIGIN}/api/v1/media/captions/v-en.vtt`,
        inLanguage: 'en-US',
        encodingFormat: 'text/vtt',
      },
    ]);
    expect('embedUrl' in data).toBeFalse();
  });

  it('describes no video that has no captions or no poster frame', () => {
    expect(videoStructuredData({ ...video, captions: [] })).toBeNull();
    expect(videoStructuredData({ ...video, thumbnailUrls: [] })).toBeNull();
  });

  it('writes no duration it was not given as whole seconds', () => {
    expect('duration' in videoStructuredData({ ...video, durationSeconds: null })!).toBeFalse();
    expect('duration' in videoStructuredData({ ...video, durationSeconds: 9.5 })!).toBeFalse();
  });
});

@Component({ template: '' })
class OriginProbe {
  readonly origin = injectPublicOrigin();
}

describe('injectPublicOrigin', () => {
  function originWith(providers: unknown[]): { origin: string; transfer: TransferState } {
    TestBed.configureTestingModule({ providers: providers as never[] });
    const origin = TestBed.createComponent(OriginProbe).componentInstance.origin;
    return { origin, transfer: TestBed.inject(TransferState) };
  }

  it('on the server, is the configured canonical origin, handed to the browser', () => {
    const { origin, transfer } = originWith([
      { provide: REQUEST, useValue: new Request('http://www.pantrycooks.example/recipes/x') },
      { provide: REQUEST_CONTEXT, useValue: { canonicalOrigin: ORIGIN } },
    ]);
    expect(origin).toBe(ORIGIN);
    expect(transfer.get(PUBLIC_ORIGIN_KEY, null)).toBe(ORIGIN);
  });

  it('on the server with none configured, is the address the page was asked on', () => {
    const { origin } = originWith([{ provide: REQUEST, useValue: new Request('http://localhost:4311/recipes/x') }]);
    expect(origin).toBe('http://localhost:4311');
  });

  it('in the browser, is the server’s, so hydration writes the same URLs, and the window’s with none', () => {
    TestBed.configureTestingModule({});
    TestBed.inject(TransferState).set(PUBLIC_ORIGIN_KEY, ORIGIN);
    expect(TestBed.createComponent(OriginProbe).componentInstance.origin).toBe(ORIGIN);

    TestBed.resetTestingModule();
    TestBed.configureTestingModule({});
    expect(TestBed.createComponent(OriginProbe).componentInstance.origin).toBe(
      TestBed.inject(DOCUMENT).location.origin,
    );
  });
});

describe('PageHead', () => {
  let head: PageHead;
  let doc: Document;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [PageHead, { provide: CSP_NONCE, useValue: 'nonce-value' }] });
    head = TestBed.inject(PageHead);
    doc = TestBed.inject(DOCUMENT);
  });

  afterEach(() => head.clear());

  it('writes a page’s canonical link, Open Graph and one structured-data script with the nonce, and replaces them', () => {
    const content = {
      title: 'Six soups · PantryCooks',
      description: 'Warming.',
      canonical: `${ORIGIN}/articles/soups`,
      openGraph: { type: 'article' as const, title: 'Six soups', url: `${ORIGIN}/articles/soups` },
      structuredData: { '@type': 'Article' },
    };
    head.show(content, 'PantryCooks');
    head.show(content, 'PantryCooks');

    expect(doc.title).toBe('Six soups · PantryCooks');
    expect(doc.head.querySelectorAll('link[rel="canonical"]').length).toBe(1);
    expect(doc.head.querySelector('meta[property="og:url"]')!.getAttribute('content')).toBe(`${ORIGIN}/articles/soups`);
    expect(doc.head.querySelector('meta[name="twitter:card"]')!.getAttribute('content')).toBe('summary');
    expect(doc.head.querySelectorAll(`#${STRUCTURED_DATA_ID}`).length).toBe(1);
    expect(doc.getElementById(STRUCTURED_DATA_ID)!.getAttribute('nonce')).toBe('nonce-value');
    expect(doc.head.querySelector('meta[name="robots"]')).toBeNull();
  });

  it('says noindex, with no canonical link, for a page with nothing to index, and takes everything away', () => {
    head.show({ title: 'Not found · PantryCooks', noindex: true }, 'PantryCooks');
    expect(doc.head.querySelector('meta[name="robots"]')!.getAttribute('content')).toBe('noindex');
    expect(doc.head.querySelector('link[rel="canonical"]')).toBeNull();

    head.clear();
    expect(doc.head.querySelector('meta[name="robots"]')).toBeNull();
  });
});
