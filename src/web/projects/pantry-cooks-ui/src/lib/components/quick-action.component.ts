import { ChangeDetectionStrategy, Component, input, output } from '@angular/core';
import { PcTone } from './badge.component';
@Component({
  selector: 'pc-quick-action',
  standalone: true,
  template: `<button type="button" (click)="activated.emit()"
    ><span class="icon" aria-hidden="true">{{ icon() }}</span
    ><strong>{{ title() }}</strong
    ><small>{{ description() }}</small
    ><span class="arrow" aria-hidden="true">→</span></button
  >`,
  host: { '[attr.data-tone]': 'tone()' },
  styles: [
    `
      :host {
        display: block;
        --tone: var(--pc-primary);
        --soft: var(--pc-primary-soft);
        --tone-text: var(--pc-primary-text);
        --tone-on: var(--pc-primary-ink);
      }
      :host([data-tone='basil']) {
        --tone: var(--pc-basil);
        --soft: var(--pc-basil-soft);
        --tone-text: var(--pc-basil-text);
        --tone-on: var(--pc-basil-on);
      }
      :host([data-tone='orange']) {
        --tone: var(--pc-orange);
        --soft: var(--pc-orange-soft);
        --tone-text: var(--pc-orange-text);
        --tone-on: var(--pc-orange-on);
      }
      :host([data-tone='amber']) {
        --tone: var(--pc-amber);
        --soft: var(--pc-amber-soft);
        --tone-text: var(--pc-amber-text);
        --tone-on: var(--pc-amber-on);
      }
      :host([data-tone='tomato']) {
        --tone: var(--pc-tomato);
        --soft: var(--pc-tomato-soft);
        --tone-text: var(--pc-tomato-text);
        --tone-on: var(--pc-tomato-on);
      }
      button {
        position: relative;
        width: 100%;
        min-height: 8.5rem;
        padding: var(--pc-space-4);
        overflow: hidden;
        border: 1px solid var(--pc-border);
        border-radius: var(--pc-radius-lg);
        background: linear-gradient(145deg, var(--pc-surface), var(--soft));
        color: var(--pc-text);
        text-align: left;
        cursor: pointer;
        transition: 0.18s var(--pc-ease);
      }
      button:hover {
        transform: translateY(-3px);
        border-color: var(--tone);
        box-shadow: var(--pc-shadow-sm);
      }
      .icon {
        display: grid;
        place-items: center;
        width: 2.25rem;
        height: 2.25rem;
        margin-bottom: 0.65rem;
        border-radius: 0.65rem;
        background: var(--tone);
        color: var(--tone-on);
        font-size: 1.1rem;
      }
      strong,
      small {
        display: block;
      }
      strong {
        font-size: var(--pc-font-size-sm);
      }
      small {
        max-width: 11rem;
        margin-top: 0.2rem;
        color: var(--pc-text-muted);
        font-size: var(--pc-font-size-xs);
        line-height: 1.35;
      }
      .arrow {
        position: absolute;
        right: 0.8rem;
        bottom: 0.55rem;
        color: var(--tone-text);
        font-size: 1.2rem;
      }
    `,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PcQuickActionComponent {
  readonly title = input.required<string>();
  readonly description = input.required<string>();
  readonly icon = input('✦');
  readonly tone = input<PcTone>('success');
  readonly activated = output<void>();
}
