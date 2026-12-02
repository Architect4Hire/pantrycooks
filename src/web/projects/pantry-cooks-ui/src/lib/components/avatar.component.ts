import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';

/** An avatar's size: a review's byline, the header's account button, a profile. */
export type PcAvatarSize = 'sm' | 'md' | 'lg';

/**
 * A person's picture, or their initials on the primary's tint when there is none.
 *
 * **Named, or decorative.** Alone it is a `role="img"` named by `name`. Beside the person's name in text — a review's
 * byline — it is `decorative`, hidden from a screen reader, which would otherwise hear the name twice. Inside the
 * header's account button the button carries the name, so it is decorative there too.
 *
 * **The picture is projected.** A profile picture is authorised and loaded by the feature that owns it, so this never
 * takes a URL: the consumer projects its own `<img pcAvatarPicture alt="">` and the initials stand in until it is
 * there. A private profile shows no picture (`.claude/rules/community.md`); that is the consumer's decision.
 *
 * Not a control. Something to press is the consumer's `<button>` around it.
 */
@Component({
  selector: 'pc-avatar',
  standalone: true,
  host: {
    '[attr.data-size]': 'size()',
    '[attr.role]': 'decorative() ? null : "img"',
    '[attr.aria-label]': 'decorative() ? null : name()',
    '[attr.aria-hidden]': 'decorative() ? "true" : null',
  },
  templateUrl: './avatar.component.html',
  styleUrl: './avatar.component.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PcAvatarComponent {
  /** The person's display name. */
  readonly name = input.required<string>();
  /** The letters to draw; empty takes the first letter of the first two words of `name`. */
  readonly initials = input('');
  readonly size = input<PcAvatarSize>('md');
  /** Hidden from a screen reader, because the name is already beside it. */
  readonly decorative = input(false);

  protected readonly letters = computed(() => {
    if (this.initials()) return this.initials().slice(0, 2).toUpperCase();
    return this.name()
      .trim()
      .split(/\s+/)
      .filter(Boolean)
      .slice(0, 2)
      .map((word) => [...word][0] ?? '')
      .join('')
      .toUpperCase();
  });
}
