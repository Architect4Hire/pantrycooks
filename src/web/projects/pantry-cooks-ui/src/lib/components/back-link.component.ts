import { ChangeDetectionStrategy, Component } from '@angular/core';

/**
 * The link back up from a page to the one it was reached from — the breadcrumb `pc-page-head` holds.
 *
 * An attribute on the consumer's own `<a>`, so the consumer keeps `routerLink` and the words, and this names
 * no route. The link's text is the place it goes ("DAM", "Recipes"), not "Back to…": the arrow already says
 * back, and it is decoration, so it is hidden from a screen reader that will read the destination anyway.
 */
@Component({
  selector: 'a[pcBackLink]',
  standalone: true,
  template: `<span aria-hidden="true">←</span><ng-content />`,
  styles: [
    `
      :host {
        display: inline-flex;
        align-items: center;
        gap: var(--pc-space-1);
        /* 44px, so it is a real target on a touch screen though it reads as a line of small text. */
        min-height: var(--pc-target-min);
        color: var(--pc-text-muted);
        overflow-wrap: anywhere;
        /* Set like a blog's category line over a headline: small capitals, tracked, the underline left to
           hover. Uppercase is presentation only; the link's text, and what a screen reader reads, is unchanged. */
        font-size: var(--pc-font-size-xs);
        font-weight: 700;
        letter-spacing: var(--pc-tracking-kicker);
        text-transform: uppercase;
        text-decoration: none;
      }
      :host(:hover) {
        color: var(--pc-primary);
        text-decoration: underline;
      }
      :host(:focus-visible) {
        outline: 2px solid var(--pc-focus);
        outline-offset: 2px;
      }
    `,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PcBackLinkComponent {}
