import { ChangeDetectionStrategy, Component, input } from '@angular/core';

/**
 * One filter in a `pc-filter-panel`: a `<fieldset>` named by its `legend` — "Ingredients", "Total time", "Diet" — around
 * the feature's own controls, ruled off from the group before it.
 *
 * A fieldset, so a screen reader hears the group's name before each control in it and the controls need no
 * repetition of it in their own labels. It owns no state and no layout beyond a stack: chips, a field, a row of
 * buttons are the feature's, drawn by the library parts it projects.
 */
@Component({
  selector: 'pc-filter-group',
  standalone: true,
  templateUrl: './filter-group.component.html',
  styleUrl: './filter-group.component.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PcFilterGroupComponent {
  /** The group's name: the fieldset's legend. */
  readonly legend = input.required<string>();
}
