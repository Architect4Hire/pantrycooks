import { ChangeDetectionStrategy, Component, input } from '@angular/core';
/**
 * A badge's tone. `success` is the primary's tint (a state that went well); the four accents are the logo's, each
 * drawn as its `-text` on its `-soft`, which clears 4.5:1 in both themes (design-system.spec.ts). Orange is the
 * commerce accent and amber the warning; neither is a second primary.
 */
export type PcTone = 'neutral' | 'success' | 'basil' | 'orange' | 'amber' | 'tomato';
@Component({
  selector: 'pc-badge',
  standalone: true,
  template: '<ng-content />',
  host: { '[attr.data-tone]': 'tone()' },
  styles: [
    `
      :host {
        display: inline-flex;
        align-items: center;
        gap: var(--pc-space-1);
        min-height: 1.5rem;
        padding: 0 0.55rem;
        border-radius: var(--pc-radius-full);
        font-size: var(--pc-font-size-xs);
        font-weight: 700;
        background: var(--pc-surface-subtle);
        color: var(--pc-text-muted);
      }
      :host([data-tone='success']) {
        background: var(--pc-primary-soft);
        color: var(--pc-primary-text);
      }
      :host([data-tone='basil']) {
        background: var(--pc-basil-soft);
        color: var(--pc-basil-text);
      }
      :host([data-tone='orange']) {
        background: var(--pc-orange-soft);
        color: var(--pc-orange-text);
      }
      :host([data-tone='amber']) {
        background: var(--pc-amber-soft);
        color: var(--pc-amber-text);
      }
      :host([data-tone='tomato']) {
        background: var(--pc-tomato-soft);
        color: var(--pc-tomato-text);
      }
    `,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PcBadgeComponent {
  readonly tone = input<PcTone>('neutral');
}
