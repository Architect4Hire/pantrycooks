import { DOCUMENT } from '@angular/common';
import { CSP_NONCE, EnvironmentProviders, REQUEST_CONTEXT, inject, makeEnvironmentProviders } from '@angular/core';
import { BEFORE_APP_SERIALIZED } from '@angular/platform-server';

/** What `server.ts` hands the Angular engine with each request it renders. */
export interface PageRequestContext {
  /** This response's CSP nonce: the gateway's, or the SSR host's own when it is reached directly. */
  readonly cspNonce: string;
  /**
   * Where the SSR host reaches Recipes' public read, by service discovery (`services__recipes-api__http__0`, which
   * the AppHost's reference sets), or null when it was given none. The server calls the owning service directly,
   * not back through the gateway (`.claude/rules/seo-ssr.md`); the browser calls the gateway (RP.1.10).
   */
  readonly recipesApiOrigin?: string | null;
  /** Where the SSR host reaches Search's public read (`services__search-api__http__0`), or null (RP.1.13). */
  readonly searchApiOrigin?: string | null;
  /**
   * Where the SSR host reaches Community's public reads of a recipe — its ratings and published reviews (CM-03,
   * RP.3.7), and its "I made it" figures and gallery (CM-04, RP.3.8) — or null
   * (`services__community-api__http__0`). A page whose Community did not answer renders each of those sections as a
   * placeholder and still renders the recipe.
   */
  readonly communityApiOrigin?: string | null;
  /**
   * Where the SSR host reaches Editorial's public read of a contributor's page — the page a byline links to (ED-09,
   * RP.4.3) — or null (`services__editorial-api__http__0`).
   */
  readonly editorialApiOrigin?: string | null;
  /**
   * Where the SSR host reaches Commerce's public read of the affiliate links a recipe or an article shows (GR-09,
   * RP.4.6), or null (`services__commerce-api__http__0`). A Commerce that did not answer costs the links, never the page.
   */
  readonly commerceApiOrigin?: string | null;
  /**
   * The one origin every canonical URL is written on (`SSR_CANONICAL_ORIGIN`, from the AppHost's
   * `Seo:CanonicalOrigin`), or null where none is configured and a page uses the address it was asked on (RP.1.12,
   * PC-171).
   */
  readonly canonicalOrigin?: string | null;
}

/**
 * On the server, the nonce Angular puts on every `<style>` it writes and on the event-replay script, read from the
 * request context `server.ts` passes (`.claude/rules/seo-ssr.md`). Null outside a request, which Angular reads as
 * "no nonce".
 *
 * In the browser `CSP_NONCE` keeps Angular's own default — the `ngCspNonce` attribute on the root element — which
 * the server writes (`AppComponent`) and the web host writes into the signed-in shell (`SpaShell`).
 */
export function provideServerCspNonce(): EnvironmentProviders {
  return makeEnvironmentProviders([
    {
      provide: CSP_NONCE,
      useFactory: (): string | null => {
        const context = inject(REQUEST_CONTEXT, { optional: true }) as Partial<PageRequestContext> | null;
        return typeof context?.cspNonce === 'string' ? context.cspNonce : null;
      },
    },
    {
      // The event-dispatch contract is the one inline script the build writes into index.html itself, so nothing at
      // render time gives it a nonce; it is given one here, just before the page is serialized. The bootstrap script
      // Angular adds beside it already carries one.
      provide: BEFORE_APP_SERIALIZED,
      multi: true,
      useFactory: () => {
        const document = inject(DOCUMENT);
        const nonce = inject(CSP_NONCE, { optional: true });
        return () => {
          if (nonce) document.getElementById(EVENT_DISPATCH_SCRIPT_ID)?.setAttribute('nonce', nonce);
        };
      },
    },
  ]);
}

/** The id Angular's build gives the inline event-dispatch contract script. */
const EVENT_DISPATCH_SCRIPT_ID = 'ng-event-dispatch-contract';
