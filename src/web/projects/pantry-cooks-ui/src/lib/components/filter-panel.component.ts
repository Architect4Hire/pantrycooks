import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  ElementRef,
  afterNextRender,
  inject,
  input,
  signal,
} from '@angular/core';

/**
 * The width, in rem, at which the panel stands beside the results rather than above them. The stylesheet's container
 * query says the same number; the two are one rule written twice, because a container query cannot be read by script.
 */
export const PC_FILTER_PANEL_WIDE_REM = 52;

let pcFilterPanelUid = 0;

/**
 * A library's filters beside its results (`search.html`'s panel): a "Filters" region holding `pc-filter-group`s, with
 * the results projected beside it in `[pcFilterPanelResults]`.
 *
 * **Two layouts, one element.** Where the frame is wide, the panel is a column at the results' left, always open, with
 * its heading and an optional `[pcFilterPanelActions]` corner ("Clear all"). Where it is narrow, the panel is a native
 * `<details>` above the results, closed until the cook opens it, its summary the heading and `activeLabel` ("2 on"),
 * so the results are the first thing on a phone. The width is the panel's own (a container query), not the
 * window's.
 *
 * **Without script.** The disclosure is the browser's own, so a phone opens it with JavaScript off. A wide frame shows
 * the column through `::details-content`, which the browser renders whether or not the element is open; with script
 * the element is also opened, so what a screen reader is told matches what is drawn. Nothing moves when script
 * arrives: the server's HTML is already laid out for either width.
 *
 * **What it does not own.** What the filters are, what is on and what changing one does: those are the feature's,
 * through the controls it projects. It counts nothing (`activeLabel` is the consumer's words).
 */
@Component({
  selector: 'pc-filter-panel',
  standalone: true,
  host: { '[attr.data-wide]': 'wide()' },
  templateUrl: './filter-panel.component.html',
  styleUrl: './filter-panel.component.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PcFilterPanelComponent {
  /** The panel's name: its heading, its summary and its region's name. */
  readonly heading = input('Filters');
  /** What is on, in the consumer's words ("2 on"), said beside the summary where the panel is folded; empty for none. */
  readonly activeLabel = input('');

  readonly headingId = `pc-filter-panel-heading-${pcFilterPanelUid++}`;

  /** Whether the frame is wide enough for a column; false on the server, which lays out both widths in CSS alone. */
  protected readonly wide = signal(false);
  /** The disclosure's state: always open while wide, the cook's to choose while narrow. */
  protected readonly open = signal(false);

  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);

  constructor() {
    const destroyRef = inject(DestroyRef);
    afterNextRender(() => {
      const element = this.host.nativeElement;
      const view = element.ownerDocument.defaultView;
      if (!view || typeof view.ResizeObserver === 'undefined') return;

      const measure = () => {
        const rem = parseFloat(view.getComputedStyle(element.ownerDocument.documentElement).fontSize) || 16;
        const wide = element.getBoundingClientRect().width >= PC_FILTER_PANEL_WIDE_REM * rem;
        if (wide === this.wide()) return;
        this.wide.set(wide);
        // Crossing into a column opens it; crossing back folds it, so the results lead on the narrow frame.
        this.open.set(wide);
      };
      const observer = new view.ResizeObserver(measure);
      observer.observe(element);
      measure();
      destroyRef.onDestroy(() => observer.disconnect());
    });
  }

  /** The browser toggled the disclosure: the cook's choice while narrow, and nothing to undo while wide. */
  protected toggled(event: Event): void {
    const details = event.target as HTMLDetailsElement;
    if (this.wide() && !details.open) {
      details.open = true;
      return;
    }
    this.open.set(details.open);
  }
}
