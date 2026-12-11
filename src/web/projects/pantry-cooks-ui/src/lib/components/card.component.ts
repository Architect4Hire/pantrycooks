import { booleanAttribute, ChangeDetectionStrategy, Component, input } from '@angular/core';

@Component({
  selector: 'pc-card',
  standalone: true,
  template: '<ng-content />',
  host: {
    '[class.pc-card--interactive]': 'interactive()',
    '[class.pc-card--flush]': 'flush()',
    '[class.pc-card--featured]': 'featured()',
  },
  styles: [
    `
      :host {
        display: block;
        padding: var(--pc-card-padding);
        border: 1px solid var(--pc-card-edge);
        border-radius: var(--pc-radius-lg);
        background: var(--pc-surface);
        color: var(--pc-text);
        box-shadow: var(--pc-shadow-sm);
      }
      /*
     * A card is a sheet in either theme and re-declares no token, so everything inside reads the page's own ink,
     * accents, ring and field colours at the ratios themes.scss holds them to. Its edge is
     * --pc-card-edge, shared with pc-dialog and pc-lightbox: a hairline on the light paper, a stronger line on the
     * dark page, where the sheet's fill is only 1.14:1 off the page. The theme decides that, not this component.
     * The dark card used to be parchment, which put every accent, the danger text and anything on a tint out of
     * reach inside it; DESIGN-SYSTEM.md, "The focus ring", has the history.
     */
      :host.pc-card--flush {
        padding: 0;
        overflow: hidden;
      }
      /*
     * The one topic on a page that matters most: the tool's tint, and the primary's on an untoned page, edged
     * in the tool's colour. At most one per page — DESIGN-SYSTEM.md, "Warmth inside the app" — or it features nothing.
     * The tint is mixed four parts to one with the sheet: on the pure tint a link fell to 4.41:1 in CreatorPantry,
     * where this came from; mixed, it holds 4.5:1 on every tint (design-system.spec.ts measures it).
     */
      :host.pc-card--featured {
        background: color-mix(in srgb, var(--pc-tone-soft) 80%, var(--pc-surface));
        border-color: var(--pc-tone);
      }
      /* Forced colours drop the tint and repaint the edge, which would leave a featured card a plain one. */
      @media (forced-colors: active) {
        :host.pc-card--featured {
          border-width: 2px;
        }
      }
      /* On paper a card is its content (RP.1.11, PC-166). The edge, the shadow and the fill set one sheet off the
         page on a screen; on paper the sheet is the page, and a box drawn round each topic spends ink and room a
         printout has none of. */
      @media print {
        :host,
        :host.pc-card--featured {
          padding: 0;
          border: 0;
          border-radius: 0;
          background: none;
          box-shadow: none;
        }
      }
      :host.pc-card--interactive {
        transition:
          transform var(--pc-duration-fast) var(--pc-ease),
          border-color var(--pc-duration-fast),
          box-shadow var(--pc-duration-fast);
        cursor: pointer;
      }
      :host.pc-card--interactive:hover {
        transform: translateY(-2px);
        border-color: color-mix(in srgb, var(--pc-primary) 45%, var(--pc-border));
        box-shadow: var(--pc-shadow-md);
      }
    `,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PcCardComponent {
  readonly interactive = input(false);
  readonly flush = input(false);
  /** The one topic on the page that matters most. At most one per page. A bare `featured` attribute turns it on. */
  readonly featured = input(false, { transform: booleanAttribute });
}
