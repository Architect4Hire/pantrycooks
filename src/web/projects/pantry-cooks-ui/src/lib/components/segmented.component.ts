import { ChangeDetectionStrategy, Component, ElementRef, effect, inject, input, isDevMode, model } from '@angular/core';

/** One answer in a segmented control. */
export interface PcSegmentedOption {
  readonly value: string;
  readonly label: string;
}

/**
 * Two to four mutually exclusive answers as one bar of pressed buttons: US / Metric.
 *
 * **Buttons, not tabs and not radios.** Each answer is a `<button aria-pressed>` in a named group, which is what it
 * is: a setting that changes what is shown in place. A tablist would promise panels; a radio group belongs in a form
 * (`PcChoiceGroupComponent`). Every button stays in the tab order, and the arrow keys move between them and choose,
 * so a keyboard user can work it either way.
 *
 * **Controlled.** `value` is the consumer's (a two-way `model`); this keeps none of its own. What a choice does —
 * converting units — is the server's.
 *
 * Pressed is drawn as a filled segment with heavier text, not by colour alone, and each segment is 44px tall.
 */
@Component({
  selector: 'pc-segmented',
  standalone: true,
  templateUrl: './segmented.component.html',
  styleUrl: './segmented.component.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PcSegmentedComponent {
  /** What the group chooses, for a screen reader ("Units"). */
  readonly label = input.required<string>();
  readonly options = input.required<readonly PcSegmentedOption[]>();
  /** The chosen answer's value; two-way. */
  readonly value = model<string>('');

  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);

  constructor() {
    // Two to four is the part's contract: one answer is not a choice, and five no longer fit a phone's width as one
    // bar. Said in development, where the consumer can fix it; a production page still draws what it was given.
    if (isDevMode()) {
      effect(() => {
        const count = this.options().length;
        if (count < 2 || count > 4) {
          console.error(
            `pc-segmented "${this.label()}" has ${count} options; it takes two to four. Use pc-select-field for more.`,
          );
        }
      });
    }
  }

  protected choose(option: PcSegmentedOption): void {
    this.value.set(option.value);
  }

  protected onKeydown(event: KeyboardEvent, index: number): void {
    const options = this.options();
    const moves: Record<string, number> = { ArrowRight: 1, ArrowDown: 1, ArrowLeft: -1, ArrowUp: -1 };
    let next: number | null = null;
    if (event.key in moves) next = (index + moves[event.key] + options.length) % options.length;
    if (event.key === 'Home') next = 0;
    if (event.key === 'End') next = options.length - 1;
    if (next === null) return;
    event.preventDefault();
    this.choose(options[next]);
    this.host.nativeElement.querySelectorAll('button')[next]?.focus();
  }
}
