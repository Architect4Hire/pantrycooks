import { ChangeDetectionStrategy, Component, computed, input, model } from '@angular/core';

import { PcIconComponent } from './icon.component';

let nextId = 0;

/**
 * A labelled − count + control: "Servings 4".
 *
 * **It counts and does nothing else.** It emits the new count through `value` (a two-way `model`); scaling the
 * recipe to that count is the server's, because scaling is deterministic domain code and the browser renders the
 * server's figures (`.claude/rules/recipes.md`). Between a press and the server's answer the consumer keeps the old
 * amounts on screen.
 *
 * **Bounded, and still focusable at a bound.** At `min` the − button is `aria-disabled` rather than `disabled`, so
 * focus is not thrown out of the control mid-press; a press there does nothing. The same for + at `max`.
 *
 * **Announced politely.** The count is an `<output>` in a polite live region, so each press is read once and a
 * run of presses is not queued. The group is named by the visible label, and each button by its own words
 * ("Fewer servings", "More servings").
 *
 * 44px buttons, for wet hands.
 */
@Component({
  selector: 'pc-servings-stepper',
  standalone: true,
  imports: [PcIconComponent],
  templateUrl: './servings-stepper.component.html',
  styleUrl: './servings-stepper.component.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PcServingsStepperComponent {
  /** The visible name of the count. */
  readonly label = input('Servings');
  /** The current count; two-way. */
  readonly value = model(4);
  readonly min = input(1);
  readonly max = input(24);
  readonly disabled = input(false);
  /** The − button's name. */
  readonly decreaseLabel = input('Fewer servings');
  /** The + button's name. */
  readonly increaseLabel = input('More servings');

  protected readonly labelId = `pc-servings-stepper-${++nextId}`;
  protected readonly atMin = computed(() => this.disabled() || this.value() <= this.min());
  protected readonly atMax = computed(() => this.disabled() || this.value() >= this.max());

  protected step(by: -1 | 1): void {
    if ((by < 0 && this.atMin()) || (by > 0 && this.atMax())) return;
    this.value.set(Math.min(this.max(), Math.max(this.min(), this.value() + by)));
  }
}
