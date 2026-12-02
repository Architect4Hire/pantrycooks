import { ChangeDetectionStrategy, Component, input, model } from '@angular/core';

let nextId = 0;

/**
 * An on/off setting that takes effect at once: "Cook from my pantry".
 *
 * **A real switch.** A `<button role="switch" aria-checked>`, named by its visible label (by id) and described by
 * the optional `description` line, so a screen reader says "Cook from my pantry, switch, on". Space and Enter are the
 * button's own. The label is a `<label for>` the button, so a press on the words flips it too.
 *
 * **Not colour alone.** On, the thumb moves across and carries a tick, and the track fills; off, the thumb is an
 * empty ring at the start. The words never change: the state is the switch's, not the label's.
 *
 * A setting saved later belongs in a form as `PcCheckboxComponent`; a switch acts now.
 */
@Component({
  selector: 'pc-switch',
  standalone: true,
  host: { '[attr.data-disabled]': 'disabled() || null' },
  templateUrl: './switch.component.html',
  styleUrl: './switch.component.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PcSwitchComponent {
  /** The visible name of the setting. */
  readonly label = input.required<string>();
  /** A line under the label saying what on means. */
  readonly description = input('');
  /** On or off; two-way. */
  readonly checked = model(false);
  readonly disabled = input(false);

  private readonly id = `pc-switch-${++nextId}`;
  protected readonly buttonId = `${this.id}-control`;
  protected readonly labelId = `${this.id}-label`;
  protected readonly descriptionId = `${this.id}-description`;

  protected toggle(): void {
    if (this.disabled()) return;
    this.checked.set(!this.checked());
  }
}
