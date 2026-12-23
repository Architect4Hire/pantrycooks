import { isPlatformServer } from '@angular/common';
import { PLATFORM_ID, RESPONSE_INIT, TransferState, inject, makeStateKey } from '@angular/core';
import { ResolveFn } from '@angular/router';

import { AdSlot } from '../../models/ad.models';
import { AffiliateLink } from '../../models/affiliate.models';
import { PublicArticle } from '../../models/article.models';
import { SearchResult } from '../../models/search.models';
import { AdsApiService } from '../../services/ads-api.service';
import { AffiliatesApiService } from '../../services/affiliates-api.service';
import { ArticlesApiService } from '../../services/articles-api.service';
import { SearchApiService } from '../../services/search-api.service';
import { UNAVAILABLE_RETRY_AFTER_SECONDS } from '../recipe/recipe-page.resolver';

/** What an article's page shows: the article and its cards, or why there is none. */
export type ArticleOutcome =
  | {
      readonly kind: 'ready';
      readonly article: PublicArticle;
      /**
       * The card for each recipe the article embeds, read from Search in **one** request beside the article itself
       * (ED-02, RP.4.4). Keyed by recipe id, because a recipe Search's copy does not hold is simply not in the
       * answer — an article naming one that has left the public draws no card for it.
       */
      readonly cards: Readonly<Record<string, SearchResult>>;
      /**
       * The affiliate link of each product the article names (GR-09, RP.4.6), read from Commerce in one request, by link
       * id. One that is off is not in the answer, so the article draws nothing for it.
       */
      readonly products: Readonly<Record<string, AffiliateLink>>;
      /** The ad slots this page draws (MN-01, RP.4.7), read with it so their space is reserved. */
      readonly ads: readonly AdSlot[];
    }
  /**
   * No published article at that address. Editorial answers this for an address nobody has taken and for every
   * article the desk has not published, and says nothing about which, so neither does the page.
   */
  | { readonly kind: 'not-found'; readonly slug: string }
  /** Editorial did not answer, or answered in a way the page cannot read. */
  | { readonly kind: 'unavailable'; readonly slug: string };

const key = (slug: string) => makeStateKey<ArticleOutcome>(`pc-article-page:${slug}`);

/**
 * Reads the article before the page renders, so the server's HTML holds its words and its cards and the page reads
 * with JavaScript off (`.claude/rules/seo-ssr.md`). The server hands its outcome to the browser through
 * `TransferState`, read once, so hydration asks nothing a second time.
 *
 * **The cards are read here, beside the article**, because they are part of the page a crawler and a reader without
 * JavaScript are shown — and because the title, the rating and the picture of each are read when the page renders
 * rather than copied into the article (the prompt's restriction). Search not answering costs the cards and not the
 * article: the prose, the lists and the headings still render, as a recipe page's own sections do when a service is
 * slow.
 *
 * An address with no published article behind it is a **404**, and an Editorial that did not answer a **503** with
 * `Retry-After`, so a crawler comes back rather than dropping the page.
 */
export const articlePageResolver: ResolveFn<ArticleOutcome> = async (route) => {
  const slug = route.paramMap.get('slug') ?? '';
  const server = isPlatformServer(inject(PLATFORM_ID));
  const transfer = inject(TransferState);
  const response = inject(RESPONSE_INIT, { optional: true });
  const state = key(slug);
  const search = inject(SearchApiService);
  const affiliates = inject(AffiliatesApiService);
  const adsApi = inject(AdsApiService);

  let outcome = transfer.get(state, null);
  if (outcome) {
    if (!server) transfer.remove(state);
  } else {
    const answer = await inject(ArticlesApiService).getArticle(slug);

    if (!answer.ok) {
      outcome =
        answer.problem.status === 404 || answer.problem.status === 400
          ? { kind: 'not-found', slug }
          : { kind: 'unavailable', slug };
    } else {
      const { blocks } = answer.value;
      const named = (ids: readonly (string | null)[]) => [...new Set(ids.filter((id): id is string => id !== null))];

      // Beside each other: parts of one page, none of which another needs.
      const [cards, links, ads] = await Promise.all([
        search.cards(named(blocks.filter((block) => block.kind === 'recipe').map((block) => block.recipeId))),
        affiliates.byIds(
          named(blocks.filter((block) => block.kind === 'product').map((block) => block.affiliateLinkId)),
        ),
        adsApi.slots('article'),
      ]);

      outcome = {
        kind: 'ready',
        article: answer.value,
        cards: Object.fromEntries((cards.ok ? cards.value : []).map((card) => [card.id, card])),
        products: Object.fromEntries((links.ok ? links.value : []).map((link) => [link.id, link])),
        ads: ads.ok ? ads.value : [],
      };
    }
  }

  if (server) transfer.set(state, outcome);
  if (response) {
    response.status = outcome.kind === 'ready' ? 200 : outcome.kind === 'not-found' ? 404 : 503;
    if (outcome.kind === 'unavailable' && response.headers instanceof Headers) {
      response.headers.set('Retry-After', String(UNAVAILABLE_RETRY_AFTER_SECONDS));
    }
  }
  return outcome;
};
