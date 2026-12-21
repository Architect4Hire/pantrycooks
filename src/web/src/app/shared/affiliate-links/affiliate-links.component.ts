import { NgTemplateOutlet } from '@angular/common';
import { ChangeDetectionStrategy, Component, booleanAttribute, input } from '@angular/core';
import { PcCardComponent, PcTopicCardComponent } from '@pantry-cooks/ui';

import { AffiliateLink } from '../../models/affiliate.models';

/**
 * Affiliate links with their disclosure (GR-09, RP.4.6): the **only** thing in PantryCooks that draws one. The sentence
 * and the links are one template, so there is no way to show a link without saying what it is; the page contract's
 * `affiliate-link` rule fails a feature that draws its own.
 *
 * The disclosure is said twice on purpose: once above the links, as a reader meets them, and on every link beside the
 * shop's name, for somebody who arrives at one by its own line or by a screen reader's list of links.
 *
 * **Nothing about the reader leaves with them.** The address is the server's, unchanged; `rel="sponsored nofollow"`
 * tells a crawler it is paid for; and `referrerpolicy="origin"` tells the shop that PantryCooks sent the visitor, which
 * an affiliate programme asks for, and never which page they were on.
 *
 * Not on paper: nobody can follow a link there.
 */
@Component({
  selector: 'pc-affiliate-links',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [NgTemplateOutlet, PcCardComponent, PcTopicCardComponent],
  templateUrl: './affiliate-links.component.html',
  styleUrl: './affiliate-links.component.scss',
})
export class AffiliateLinksComponent {
  readonly links = input.required<readonly AffiliateLink[]>();

  /** The card's heading, on a page made of titled cards. Left out, the card is an aside in the prose it sits in. */
  readonly heading = input('');

  /** Whether each says what it is for — "For Dutch oven" — where the page around it does not. */
  readonly saysWhatFor = input(false, { transform: booleanAttribute });
}
