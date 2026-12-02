import { ChangeDetectionStrategy, Component, input } from '@angular/core';

/**
 * One day of a meal plan: the day, its meal and a short note — "Mon · Chicken tikka masala · Today".
 *
 * **The meal is projected.** It is usually the consumer's own link to the recipe, or a button to fill an empty day
 * ("+ Add a dinner"), so the route and the action stay in the feature.
 *
 * **Today** is marked with `aria-current="date"` and a heavier edge as well as the word the consumer gives as `note`.
 * **Empty** draws the day dashed and muted, so a gap in the week is seen at a glance.
 *
 * `day` is short ("Mon") and `dayName` the full name a screen reader hears ("Monday"). The dates, the household's
 * time zone and what counts as today are the server's (`.claude/rules/api-contract.md`).
 */
@Component({
  selector: 'pc-plan-day',
  standalone: true,
  host: {
    '[attr.data-today]': 'today() || null',
    '[attr.data-empty]': 'empty() || null',
    '[attr.aria-current]': 'today() ? "date" : null',
  },
  templateUrl: './plan-day.component.html',
  styleUrl: './plan-day.component.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PcPlanDayComponent {
  /** The day as shown ("Mon"). */
  readonly day = input.required<string>();
  /** The day as said ("Monday"). Empty says `day`. */
  readonly dayName = input('');
  /** A few words after the meal ("Leftovers", "25 min", "Today"). */
  readonly note = input('');
  readonly today = input(false);
  /** No meal planned. */
  readonly empty = input(false);
}
