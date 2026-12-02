import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';

/**
 * The header's cart or list count: a small orange disc on the corner of its button.
 *
 * **Read with its button, not on its own.** It is `aria-hidden`: the button it sits in says the count in its name
 * ("Shopping list, 5 items"), which the consumer writes. A number read twice, or a bare "5" after the name, says
 * nothing useful.
 *
 * Nothing is drawn at zero. Above `max` it reads "99+". Orange, because it is commerce (`.claude/rules/design-system.md`):
 * `--pc-orange` with `--pc-orange-on`.
 */
@Component({
  selector: 'pc-count-badge',
  standalone: true,
  host: { 'aria-hidden': 'true', '[attr.data-empty]': 'count() <= 0 || null' },
  templateUrl: './count-badge.component.html',
  styleUrl: './count-badge.component.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PcCountBadgeComponent {
  /** The server's count. */
  readonly count = input.required<number>();
  readonly max = input(99);

  protected readonly text = computed(() => (this.count() > this.max() ? `${this.max()}+` : String(this.count())));
}
