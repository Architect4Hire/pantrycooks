import { ChangeDetectionStrategy, Component } from '@angular/core';

/**
 * Something is on its way: one arc of a thin ring, turning.
 *
 * **For something happening now.** A busy `pcButton` draws it before its label, while the action the cook just
 * pressed is in flight, and a busy `pc-status-pill` in place of its glyph, while a process is running. A region that is loading draws `pc-skeleton`, the shape of what is coming, and no spinner. A
 * feature does not draw a spinner of its own; the page contract's `spinner` rule fails one that does.
 *
 * **Sized and coloured by where it sits.** `1em` square in `currentColor`, so it takes the size and colour of the
 * text around it — a button's label, a muted placeholder — and needs no tokens of its own beyond its pace,
 * `--pc-duration-spinner`.
 *
 * **It says nothing.** `aria-hidden`: whatever is waiting says so itself — a busy button's `aria-busy` and words, a
 * loading region's `aria-busy` and its one status sentence. Under reduced motion it is a still arc; global.css only
 * shortens an animation, so it is turned off here.
 */
@Component({
  selector: 'pc-spinner',
  standalone: true,
  host: { 'aria-hidden': 'true' },
  templateUrl: './spinner.component.html',
  styleUrl: './spinner.component.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PcSpinnerComponent {}
