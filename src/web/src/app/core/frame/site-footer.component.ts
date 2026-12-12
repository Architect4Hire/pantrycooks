import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { RouterLink } from '@angular/router';

import { SiteHalf } from './site-header.component';

/**
 * The foot of every page, in both halves: the wordmark, what PantryCooks is for, and the pages a visitor may want
 * from anywhere. It closes the page off, so a short page ends on the site rather than on an empty field of cream,
 * and it gives "Privacy and your data" — which the consent banner promises is always there — a permanent home.
 * Held to the same column as the header and the page. It names only pages that exist.
 */
@Component({
  selector: 'pc-site-footer',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink],
  templateUrl: './site-footer.component.html',
  styleUrl: './site-footer.component.scss',
})
export class SiteFooterComponent {
  readonly half = input.required<SiteHalf>();
}
