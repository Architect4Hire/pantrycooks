import { ChangeDetectionStrategy, Component, computed, effect, inject } from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { map } from 'rxjs';
import {
  PcBackLinkComponent,
  PcButtonComponent,
  PcCardComponent,
  PcCardGridComponent,
  PcNoticeComponent,
  PcPageHeadComponent,
  PcRecipeCardComponent,
} from '@pantry-cooks/ui';

import { injectPublicOrigin } from '../../core/public-origin';
import { RecipeBoxStore } from '../../core/recipe-box/recipe-box.store';
import { canonicalUrl } from '../../core/seo/canonical';
import { PageHead } from '../../core/seo/page-head';
import { SITE_NAME, StructuredDataAuthor, articleStructuredData } from '../../core/seo/structured-data';
import { AffiliateLink } from '../../models/affiliate.models';
import { ArticleBlock } from '../../models/article.models';
import { AdSlotComponent } from '../../shared/ad-slot/ad-slot.component';
import { AffiliateLinksComponent } from '../../shared/affiliate-links/affiliate-links.component';
import { contributorPath } from '../contributor/contributor-words';
import { RecipePictureComponent } from '../recipe/recipe-picture.component';
import { DIFFICULTY_WORDS, minutesWords, ratingCountWords } from '../recipe/recipe-words';
import { ArticleOutcome } from './article-page.resolver';
import { articlePath, bylineWords, publishedWords } from './article-words';

/**
 * An article's public page (ED-02, RP.4.4): a **detail page** at reading width — the title, the standfirst, the names
 * under it, and the blocks the desk built it out of, in order.
 *
 * **An embedded card shows the recipe's live title, rating and image**, which is the prompt's restriction: the
 * article holds a recipe's id and nothing else, and every card on the page is read from Search when the page renders,
 * in one request beside the article itself. A recipe that has left the public is not in Search's answer, so the page
 * draws no card for it rather than a card for something nobody may read.
 *
 * **In the server HTML**, read before the page renders, so the prose, the lists and the cards are all there with
 * JavaScript off (`.claude/rules/seo-ssr.md`). The one thing that hydrates is each card's save toggle, which is
 * personal and says nothing on the server.
 */
@Component({
  selector: 'pc-article',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    RouterLink,
    PcBackLinkComponent,
    PcButtonComponent,
    PcCardComponent,
    PcCardGridComponent,
    PcNoticeComponent,
    PcPageHeadComponent,
    PcRecipeCardComponent,
    AdSlotComponent,
    AffiliateLinksComponent,
    RecipePictureComponent,
  ],
  providers: [PageHead],
  templateUrl: './article-page.component.html',
  styleUrl: './article-page.component.scss',
})
export class ArticlePageComponent {
  private readonly route = inject(ActivatedRoute);
  private readonly head = inject(PageHead);
  private readonly origin = injectPublicOrigin();

  /** Where "Try again" goes: this page's own address, so a full load retries the read the server made. */
  protected readonly here = inject(Router).url;

  protected readonly contributorPath = contributorPath;
  protected readonly publishedWords = publishedWords;
  protected readonly bylineWords = bylineWords;
  protected readonly minutesWords = minutesWords;
  protected readonly difficultyWords = DIFFICULTY_WORDS;
  protected readonly ratingCountWords = ratingCountWords;

  protected readonly outcome = toSignal(this.route.data.pipe(map((data) => data['article'] as ArticleOutcome)), {
    requireSync: true,
  });

  protected readonly article = computed(() => {
    const outcome = this.outcome();
    return outcome.kind === 'ready' ? outcome.article : null;
  });

  /** The card for each embedded recipe, by id, as Search answered it when the page rendered. */
  protected readonly cards = computed(() => {
    const outcome = this.outcome();
    return outcome.kind === 'ready' ? outcome.cards : {};
  });

  /** The affiliate link of each product, by id, as Commerce answered it when the page rendered (GR-09, RP.4.6). */
  private readonly products = computed(() => {
    const outcome = this.outcome();
    return outcome.kind === 'ready' ? outcome.products : {};
  });

  /**
   * The blocks the page draws: every one but a recipe whose card Search did not answer for, and a product whose link
   * Commerce did not. A card nobody may read is left out rather than drawn as a gap, which is also what happens to a
   * recipe that has left the public and a link an editor has turned off.
   */
  protected readonly blocks = computed<readonly ArticleBlock[]>(() => {
    const cards = this.cards();
    const products = this.products();
    return (this.article()?.blocks ?? []).filter((block) => {
      if (block.kind === 'recipe') return block.recipeId !== null && block.recipeId in cards;
      if (block.kind === 'product') return block.affiliateLinkId !== null && block.affiliateLinkId in products;
      return true;
    });
  });

  /**
   * The blocks as the page lays them out: a run of recipe blocks is **one** group, so a roundup's cards fill the
   * grid's columns side by side instead of each sitting alone in a half-width track — and a run of products is one card
   * under one disclosure.
   */
  protected readonly groups = computed<readonly ArticleGroup[]>(() => {
    const groups: ArticleGroup[] = [];

    for (const block of this.blocks()) {
      const last = groups.at(-1);
      const kind = block.kind === 'recipe' ? 'recipes' : block.kind === 'product' ? 'products' : 'block';

      if (kind !== 'block' && last?.kind === kind) last.blocks.push(block);
      else groups.push({ kind, blocks: [block] });
    }

    return groups;
  });

  /**
   * Whether the article embeds recipes whose cards are not on the page. Said rather than left out: an article whose
   * cards are all missing because Search did not answer would otherwise read as an article the desk wrote without
   * them.
   */
  protected readonly cardsMissing = computed(() => {
    const cards = this.cards();
    return (this.article()?.blocks ?? []).some(
      (block) => block.kind === 'recipe' && (block.recipeId === null || !(block.recipeId in cards)),
    );
  });

  /** The heading of a page that has no article to show: one head serves every state (DESIGN-SYSTEM.md). */
  protected readonly heading = computed(() => {
    const outcome = this.outcome();
    switch (outcome.kind) {
      case 'ready':
        return outcome.article.title;
      case 'not-found':
        return 'There is nothing to read at this address';
      default:
        return 'This article could not be loaded';
    }
  });

  /** Whether each card's recipe is in the account's recipe box (RP.1.19); `null` hides its toggle. */
  protected readonly box = inject(RecipeBoxStore);

  /** One card, as the block's recipe id names it. */
  protected card(block: ArticleBlock) {
    return block.recipeId === null ? null : (this.cards()[block.recipeId] ?? null);
  }

  /** The ad after the last block, where this deployment has ads (MN-01, RP.4.7). */
  protected readonly ad = computed(() => {
    const outcome = this.outcome();
    return outcome.kind === 'ready' ? (outcome.ads.find((slot) => slot.key === 'article-end') ?? null) : null;
  });

  /** A run of products as the links Commerce answered for them, in the article's order. */
  protected linksOf(blocks: readonly ArticleBlock[]): readonly AffiliateLink[] {
    const products = this.products();
    return blocks.flatMap((block) => (block.affiliateLinkId ? (products[block.affiliateLinkId] ?? []) : []));
  }

  constructor() {
    // One read for the cards on screen. Nothing on the server, and nothing for a visitor who is not signed in.
    effect(
      () =>
        void this.box.watch(
          this.blocks()
            .map((block) => block.recipeId)
            .filter((recipeId): recipeId is string => recipeId !== null),
        ),
    );

    // Written as the data arrives rather than from an effect, so the server has the head in hand before it
    // serializes the page.
    this.route.data.pipe(takeUntilDestroyed()).subscribe(() => {
      const article = this.article();

      if (!article) {
        this.head.show({ title: `${this.heading()} · ${SITE_NAME}`, noindex: true }, SITE_NAME);
        return;
      }

      const url = canonicalUrl(articlePath(article.slug), this.origin);
      const description = article.summary ?? '';

      // The names under the title, as the data carries them: a person where the desk published their page, and the
      // name alone where it has not (ED-09, RP.4.3) — a crawler is told exactly what a reader is told.
      const authors: StructuredDataAuthor[] = article.byline.map((name) => ({
        kind: 'person',
        name: name.name,
        url: name.linked ? canonicalUrl(contributorPath(name.slug), this.origin) : null,
      }));

      this.head.show(
        {
          title: `${article.title} · ${SITE_NAME}`,
          description,
          canonical: url,
          openGraph: { type: 'article', title: `${article.title} · ${SITE_NAME}`, description, url, image: null },
          structuredData: articleStructuredData({
            url,
            origin: this.origin,
            headline: article.title,
            description: article.summary,

            // No picture of its own: an article's pictures are its recipe cards', and alt text is never made up
            // (`.claude/rules/media.md`). The prompt that gives Editorial a Media projection adds one.
            images: [],
            datePublished: article.publishedAt ?? article.updatedAt,
            dateModified: article.updatedAt,
            authors,
          }),
        },
        SITE_NAME,
      );
    });
  }
}

/** One run of the page's layout: a single block, a run of recipe cards in one grid, or a run of products in one card. */
interface ArticleGroup {
  readonly kind: 'block' | 'recipes' | 'products';
  readonly blocks: ArticleBlock[];
}
