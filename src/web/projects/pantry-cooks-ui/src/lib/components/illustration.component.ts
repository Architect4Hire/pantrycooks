import { ChangeDetectionStrategy, Component, input } from '@angular/core';

/** The drawn set. Each names what it shows, not where it is used. One list, so the type cannot drift. */
export const PC_ILLUSTRATION_NAMES = [
  'recipe',
  'picture',
  'pantry',
  'basket',
  'article',
  'calendar',
  'pot',
  'search',
  'sparkle',
] as const;

export type PcIllustrationName = (typeof PC_ILLUSTRATION_NAMES)[number];

/**
 * A small line drawing for an empty state, or for a card with no picture of its own: a recipe card and a bowl, a
 * plated dish under steam, jars on a shelf, a shopping basket, a page and a pen, a calendar, a pot on the boil, a
 * magnifier, sparkles.
 *
 * **Drawn for this library.** Not stock, not traced, not made by a model, and no drawing of food carries a claim:
 * a plate is a plate. One colour, `currentColor`, for the lines, a faint wash behind them and the few filled
 * shapes — so it takes whatever colour it sits in, and on a toned page that is `--pc-tone-text`.
 *
 * **Decorative.** `aria-hidden` and not focusable: the title and sentence beside it say everything it shows.
 *
 * Its size is `--pc-illustration-size` (7rem unless the host sets it), scaled from a 120-unit square.
 */
@Component({
  selector: 'pc-illustration',
  standalone: true,
  host: { 'aria-hidden': 'true', '[attr.data-name]': 'name()' },
  template: `
    <svg
      viewBox="0 0 120 120"
      focusable="false"
      fill="none"
      stroke="currentColor"
      stroke-width="3"
      stroke-linecap="round"
      stroke-linejoin="round"
    >
      <circle class="wash" cx="60" cy="60" r="54" />
      @switch (name()) {
        @case ('recipe') {
          <rect x="18" y="20" width="50" height="70" rx="7" />
          <path d="M28 34h24" stroke-width="4" />
          <path d="M28 46h30M28 55h22M28 64h27M28 73h16" />
          <path class="fill" d="M70 82h38a19 19 0 0 1-38 0z" />
          <path d="M100 46l-9 30" />
          <ellipse cx="101.5" cy="41" rx="4" ry="6" transform="rotate(16 101.5 41)" />
        }
        @case ('picture') {
          <rect x="16" y="24" width="88" height="70" rx="9" />
          <path d="M30 76h60" />
          <ellipse class="fill" cx="60" cy="76" rx="26" ry="7" />
          <path d="M42 74a18 14 0 0 1 36 0" />
          <path d="M52 52c-4-5 4-8 0-13M62 50c-4-5 4-8 0-13M72 52c-4-5 4-8 0-13" />
        }
        @case ('pantry') {
          <path d="M12 98h96" stroke-width="4" />
          <path d="M12 58h96" />
          <rect class="fill" x="20" y="66" width="22" height="32" rx="5" />
          <path d="M22 66v-5h18v5" />
          <rect x="49" y="72" width="22" height="26" rx="5" />
          <path d="M51 72v-5h18v5" />
          <path d="M54 84h12" />
          <rect class="fill" x="78" y="62" width="22" height="36" rx="5" />
          <path d="M80 62v-5h18v5" />
          <rect x="24" y="26" width="18" height="32" rx="4" />
          <path d="M27 26v-5h12v5" />
          <rect class="fill" x="50" y="34" width="20" height="24" rx="4" />
          <path d="M80 58c0-10 6-18 14-18s14 8 14 18" />
        }
        @case ('basket') {
          <path d="M40 46l14-26M80 46L66 20" />
          <path class="fill" d="M14 46h92l-10 48a8 8 0 0 1-8 6H32a8 8 0 0 1-8-6z" />
          <path d="M10 46h100" stroke-width="4" />
          <path d="M42 60v26M60 60v26M78 60v26" />
        }
        @case ('article') {
          <path d="M24 18h40l16 16v62a6 6 0 0 1-6 6H24a6 6 0 0 1-6-6V24a6 6 0 0 1 6-6z" />
          <path d="M64 18v16h16" />
          <path d="M30 42h28" stroke-width="4" />
          <path d="M30 55h38M30 64h38M30 73h30M30 82h34" />
          <path class="fill" d="M88 98l14-28 7 3.5-14 28-8 3z" />
          <path d="M99 76l7 3.5" />
        }
        @case ('calendar') {
          <rect x="16" y="24" width="88" height="74" rx="9" />
          <path d="M16 44h88" />
          <path d="M38 16v16M82 16v16" />
          <path d="M30 58h8M48 58h8M66 58h8M84 58h8M30 72h8M48 72h8M30 86h8M48 86h8" />
          <circle class="fill" cx="76" cy="79" r="12" />
          <path d="M70 79l4.5 4.5 8-9" />
        }
        @case ('pot') {
          <path d="M44 34c-4-5 4-9 0-15M60 32c-4-5 4-9 0-15M76 34c-4-5 4-9 0-15" />
          <path d="M20 50h80" stroke-width="4" />
          <path class="fill" d="M26 50h68v34a14 14 0 0 1-14 14H40a14 14 0 0 1-14-14z" />
          <path d="M26 60H12M94 60h14" stroke-width="4" />
          <path d="M52 44h16" />
        }
        @case ('search') {
          <circle class="fill" cx="50" cy="50" r="28" />
          <path d="M71 71l26 26" stroke-width="7" />
          <path d="M38 44h24M38 54h16" />
        }
        @case ('sparkle') {
          <path class="fill" d="M52 26l8 22 22 8-22 8-8 22-8-22-22-8 22-8z" />
          <path d="M92 18l4 10 10 4-10 4-4 10-4-10-10-4 10-4z" />
          <path d="M90 76l3 7 7 3-7 3-3 7-3-7-7-3 7-3z" />
        }
      }
    </svg>
  `,
  styles: [
    `
      :host {
        display: inline-block;
        flex: none;
        width: var(--pc-illustration-size, 7rem);
        height: var(--pc-illustration-size, 7rem);
      }
      svg {
        display: block;
        width: 100%;
        height: 100%;
        overflow: visible;
      }
      .wash {
        fill: currentColor;
        fill-opacity: 0.08;
        stroke: none;
      }
      .fill {
        fill: currentColor;
        fill-opacity: 0.16;
      }
      .solid {
        fill: currentColor;
      }
      /* Forced colours keep the lines; the wash and the tints would only be noise there. */
      @media (forced-colors: active) {
        .wash {
          display: none;
        }
        .fill {
          fill: none;
        }
      }
    `,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PcIllustrationComponent {
  /** Which drawing. */
  readonly name = input.required<PcIllustrationName>();
}
