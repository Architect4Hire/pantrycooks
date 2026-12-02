import { ChangeDetectionStrategy, Component, computed, input, output } from '@angular/core';

import { PcIconComponent } from './icon.component';

/** What a filter token does to the results: keeps what has it, leaves out what has it, or is simply on. */
export type PcTokenChipKind = 'include' | 'exclude' | 'active';

const KIND_WORDS: Readonly<Record<PcTokenChipKind, string>> = {
  include: 'Including',
  exclude: 'Excluding',
  active: 'Filter',
};

/**
 * One filter that is on, with a button to take it off: "+ chicken ×", "− mushrooms ×", "Gluten-free ×".
 *
 * **What it does is said, not only drawn.** An include reads "+" and an exclude "−" on their own fills, and a screen
 * reader hears "Including chicken" or "Excluding mushrooms" before the name. The remove button is named
 * "Remove filter: chicken" unless the consumer names it otherwise, and is 44px so a thumb finds it.
 *
 * **It removes nothing itself.** `removed` says the person asked; the feature drops the filter and runs the search.
 */
@Component({
  selector: 'pc-token-chip',
  standalone: true,
  imports: [PcIconComponent],
  host: { '[attr.data-kind]': 'kind()' },
  templateUrl: './token-chip.component.html',
  styleUrl: './token-chip.component.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PcTokenChipComponent {
  /** The filter's own words ("chicken", "Gluten-free"). */
  readonly label = input.required<string>();
  readonly kind = input<PcTokenChipKind>('active');
  /** The remove button's name. Empty says "Remove filter: <label>". */
  readonly removeLabel = input('');

  readonly removed = output<void>();

  protected readonly kindWord = computed(() => KIND_WORDS[this.kind()]);
  protected readonly glyph = computed(() => (this.kind() === 'include' ? '+' : this.kind() === 'exclude' ? '−' : ''));
  protected readonly buttonName = computed(() => this.removeLabel() || `Remove filter: ${this.label()}`);
}
