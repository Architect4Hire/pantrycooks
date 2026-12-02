import { ChangeDetectionStrategy, Component, input } from '@angular/core';

let nextId = 0;

/**
 * One aisle of a shopping list: an uppercase aisle name over the `pc-check-row`s the feature projects.
 *
 * **A named group.** The rows sit in a `role="group"` labelled by the aisle's name, so a screen reader entering
 * "Dairy" hears where it is. The name is drawn small and spaced in capitals; it is still the server's word for the
 * aisle, never hidden, and an unknown ingredient's aisle is "Other" (`.claude/rules/pantry.md`).
 *
 * What is in the aisle, its order and what ticking a row does are the feature's.
 */
@Component({
  selector: 'pc-aisle-group',
  standalone: true,
  templateUrl: './aisle-group.component.html',
  styleUrl: './aisle-group.component.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PcAisleGroupComponent {
  /** The aisle's name ("Produce"). */
  readonly name = input.required<string>();

  protected readonly nameId = `pc-aisle-group-${++nextId}`;
}
