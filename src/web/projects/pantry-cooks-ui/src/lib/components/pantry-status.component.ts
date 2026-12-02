import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';

/** The four states a recipe's ingredient line can be in against a household's pantry. The server decides which. */
export type PcPantryStatus = 'have' | 'low' | 'missing' | 'always';

/** The word each state says when the consumer gives none of its own. */
export const PC_PANTRY_STATUS_WORDS: Readonly<Record<PcPantryStatus, string>> = {
  have: 'Have',
  low: 'Running low',
  missing: 'Missing',
  always: 'Always have',
};

const PANTRY_STATUS_GLYPHS: Readonly<Record<PcPantryStatus, string>> = {
  have: '✓',
  low: '◐',
  missing: '○',
  always: '∞',
};

/**
 * One ingredient line's pantry match: a glyph and a word on the state's fixed `--pc-status-*` tokens.
 *
 * **The server's state, never the browser's.** `status` is what Household's pantry match decided for this line
 * (`.claude/rules/pantry.md`); this component draws it and computes nothing. A unit-incompatible amount the server
 * counted as "have, amount unknown" arrives as `have` with the consumer's own `label`.
 *
 * **Never colour alone.** Each state has its own glyph — a tick, a half-filled disc, an empty ring, an infinity — and
 * always a word, so the four read the same in forced colours, in greyscale and to a screen reader. `label` replaces
 * the word with a more particular one ("In fridge"); the glyph stays the state's.
 *
 * The four token families are fixed (`.claude/rules/design-system.md`): have is basil, low amber, missing orange
 * and always neutral, and they mean those states and nothing else.
 */
@Component({
  selector: 'pc-pantry-status',
  standalone: true,
  host: { '[attr.data-status]': 'status()' },
  templateUrl: './pantry-status.component.html',
  styleUrl: './pantry-status.component.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PcPantryStatusComponent {
  /** The line's state, as the server's pantry match decided it. */
  readonly status = input.required<PcPantryStatus>();
  /** A more particular word than the state's own ("In fridge"). Empty uses the state's word. */
  readonly label = input('');

  protected readonly word = computed(() => this.label() || PC_PANTRY_STATUS_WORDS[this.status()]);
  protected readonly glyph = computed(() => PANTRY_STATUS_GLYPHS[this.status()]);
}
