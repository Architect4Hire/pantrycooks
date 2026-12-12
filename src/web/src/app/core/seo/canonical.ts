import { absoluteUrl } from './structured-data';

/**
 * A page's canonical URL (RP.1.12, PC-171): the one address a search engine should index it under, which its
 * `<link rel="canonical">`, `og:url`, structured data and sitemap entry all name.
 *
 * - Its own path on the canonical origin (`Seo:CanonicalOrigin`, or the address the page was asked on where none is
 *   configured), never carrying a query string or a fragment: a filter, a tracking tag or a step's anchor is the same
 *   page.
 * - Except where the content's canonical page is elsewhere: a syndicated recipe keeps its source's URL
 *   (`.claude/rules/recipes.md`). `sourceCanonical` is that URL when the owning service answers one; none does
 *   until PantryPress intake (PF-02), so today every page is its own canonical. Only an absolute `https:` URL is
 *   taken; anything else falls back to the page's own address rather than pointing a crawler somewhere odd.
 */
export function canonicalUrl(path: string, origin: string, sourceCanonical: string | null = null): string {
  if (sourceCanonical) {
    try {
      const source = new URL(sourceCanonical);
      if (source.protocol === 'https:') return source.href;
    } catch {
      // Not a URL: the page's own address below.
    }
  }
  const own = new URL(absoluteUrl(path, origin));
  own.search = '';
  own.hash = '';
  return own.href;
}
