import { ChangeDetectionStrategy, Component, input } from '@angular/core';
export type PcDiffKind = 'added' | 'removed' | 'changed' | 'moved' | 'unchanged' | 'warning' | 'selected';
const PC_DIFF_LEGEND_GLYPHS: Record<PcDiffKind, string> = {
  added: '+',
  removed: '−',
  changed: '~',
  moved: '↕',
  unchanged: '·',
  warning: '!',
  selected: '✓',
};
const PC_DIFF_LEGEND_DEFAULT_LABELS: Record<PcDiffKind, string> = {
  added: 'Added',
  removed: 'Removed',
  changed: 'Changed',
  moved: 'Moved',
  unchanged: 'Unchanged',
  warning: 'Needs attention',
  selected: 'Selected',
};
const PC_DIFF_LEGEND_ORDER: PcDiffKind[] = ['added', 'removed', 'changed', 'moved', 'unchanged', 'warning', 'selected'];
/**
 * The glyph the legend prints for a kind. Exported so a surface that marks up individual changes shows the
 * same symbol its legend explains — a private copy in a feature would be free to drift, and a legend that
 * explains a glyph nothing renders is worse than none.
 */
export function pcDiffGlyph(kind: PcDiffKind): string {
  return PC_DIFF_LEGEND_GLYPHS[kind];
}
/**
 * The legend's own wording for a kind. Exported for the same reason as {@link pcDiffGlyph}, and needed for a
 * second reason: the glyph carries meaning by color and shape, so the text beside it is what makes a change
 * readable to a screen reader and in a high-contrast mode (WCAG 2.2 AA, 1.4.1).
 */
export function pcDiffLabel(kind: PcDiffKind): string {
  return PC_DIFF_LEGEND_DEFAULT_LABELS[kind];
}
@Component({
  selector: 'pc-diff-legend',
  standalone: true,
  template:
    '<ul class="legend" role="list">@for(kind of show(); track kind){<li class="entry" [attr.data-kind]="kind"><span class="swatch" aria-hidden="true">{{glyphFor(kind)}}</span><span class="label">{{labelFor(kind)}}</span></li>}</ul>',
  styles: [
    `
      :host {
        display: block;
      }
      .legend {
        display: flex;
        flex-wrap: wrap;
        gap: var(--pc-space-3);
        margin: 0;
        padding: 0;
        list-style: none;
      }
      .entry {
        display: inline-flex;
        align-items: center;
        gap: var(--pc-space-1);
        font-size: var(--pc-font-size-sm);
        color: var(--pc-text);
      }
      .swatch {
        display: inline-flex;
        align-items: center;
        justify-content: center;
        min-width: 1.25rem;
        height: 1.25rem;
        padding: 0 0.25rem;
        border-radius: var(--pc-radius-sm);
        font-size: var(--pc-font-size-xs);
        font-weight: 700;
        line-height: 1;
        background: var(--pc-surface-subtle);
        color: var(--pc-text-muted);
      }
      .entry[data-kind='added'] .swatch {
        background: var(--pc-primary-soft);
        color: var(--pc-primary-text);
      }
      .entry[data-kind='removed'] .swatch {
        background: var(--pc-danger-soft);
        color: var(--pc-danger);
      }
      .entry[data-kind='changed'] .swatch {
        background: var(--pc-amber-soft);
        color: var(--pc-amber-text);
      }
      .entry[data-kind='moved'] .swatch {
        background: var(--pc-surface-raised);
        color: var(--pc-primary-text);
      }
      .entry[data-kind='unchanged'] .swatch {
        background: var(--pc-surface-subtle);
        color: var(--pc-text-muted);
      }
      .entry[data-kind='warning'] .swatch {
        background: var(--pc-tomato-soft);
        color: var(--pc-tomato-text);
      }
      .entry[data-kind='selected'] .swatch {
        background: var(--pc-primary-soft);
        color: var(--pc-primary-text);
      }
    `,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PcDiffLegendComponent {
  readonly show = input<PcDiffKind[]>(PC_DIFF_LEGEND_ORDER);
  readonly labels = input<Partial<Record<PcDiffKind, string>>>({});
  glyphFor(kind: PcDiffKind): string {
    return pcDiffGlyph(kind);
  }
  labelFor(kind: PcDiffKind): string {
    return this.labels()[kind] ?? pcDiffLabel(kind);
  }
}
