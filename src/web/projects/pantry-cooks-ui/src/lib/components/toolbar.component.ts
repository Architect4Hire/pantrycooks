import { ChangeDetectionStrategy, Component, ElementRef, inject, input } from '@angular/core';

@Component({
  selector: 'pc-toolbar',
  standalone: true,
  template: `<div
    class="pc-toolbar"
    role="toolbar"
    aria-orientation="horizontal"
    [attr.aria-label]="ariaLabel()"
    [attr.aria-disabled]="disabled() ? true : null"
    [class.pc-toolbar--disabled]="disabled()"
    [attr.aria-busy]="loading() ? true : null"
    (keydown)="onKeydown($event)"
    ><div class="group"><ng-content select="[pcToolbarSearch]" /></div
    ><div class="group"><ng-content select="[pcToolbarFilters]" /></div
    ><div class="group"><ng-content select="[pcToolbarActions]" /></div
    ><details class="overflow"
      ><summary><span class="chevron" aria-hidden="true">⋯</span>More actions</summary
      ><div class="overflow-content"><ng-content select="[pcToolbarOverflow]" /></div></details
  ></div>`,
  styles: [
    `
      :host {
        display: block;
      }
      /* flex-end, not center: a group whose fields show their label (pc-field in the search slot) is taller than
       a chip or a select, and centring it set its controls half a label higher than theirs. On the bottom edge,
       every control in a line sits on the same line. */
      .pc-toolbar {
        display: flex;
        flex-wrap: wrap;
        gap: var(--pc-space-3);
        align-items: flex-end;
      }
      .pc-toolbar--disabled {
        opacity: 0.6;
        pointer-events: none;
      }
      /* max-width so a group is never wider than the toolbar: without it a select with one long option sizes
       its group to that option and pushes the page sideways at 320px, where max-width:100% on the select
       has nothing definite to be a percentage of. */
      .group {
        display: flex;
        flex-wrap: wrap;
        gap: var(--pc-space-2);
        align-items: center;
        min-width: 0;
        max-width: 100%;
      }
      /* A slot given nothing takes no room, and no gap beside it. */
      .group:empty {
        display: none;
      }
      /* The search takes the room the line has, up to a field's measure: a search box is what a toolbar is for,
       and one sized to its placeholder read as an afterthought beside its own button. It still wraps above the
       filters when the line runs out. */
      .group:first-child:not(:empty) {
        flex: 1 1 18rem;
        max-width: min(100%, var(--pc-measure-field));
      }
      .overflow {
        position: relative;
      }
      /* A "More actions" control that opens onto nothing is worse than no control, so the disclosure is
       hidden until the consumer projects something into the overflow slot. The slot can only be measured
       once it exists, and it only exists because the disclosure is rendered — so this is a presence test
       on rendered children rather than an @if that would leave nothing to measure. display:none also
       drops the summary out of the roving-tabindex sweep below, which skips unrendered elements. */
      .overflow:not(:has(.overflow-content > *)) {
        display: none;
      }
      .overflow summary {
        list-style: none;
        display: inline-flex;
        align-items: center;
        gap: var(--pc-space-1);
        min-height: var(--pc-target-min);
        padding: 0 var(--pc-space-3);
        border: 1px solid var(--pc-border);
        border-radius: var(--pc-radius-md);
        background: var(--pc-surface);
        color: var(--pc-text);
        font: 600 var(--pc-font-size-sm)/var(--pc-leading-tight) var(--pc-font-sans);
        cursor: pointer;
        user-select: none;
      }
      .overflow summary::-webkit-details-marker {
        display: none;
      }
      .overflow summary:hover {
        background: var(--pc-surface-subtle);
        border-color: var(--pc-border-strong);
      }
      .overflow[open] summary {
        border-color: var(--pc-primary);
      }
      .chevron {
        font-size: var(--pc-font-size-md);
        line-height: 1;
        color: var(--pc-text-muted);
      }
      .overflow-content {
        display: none;
        position: absolute;
        top: calc(100% + var(--pc-space-1));
        right: 0;
        flex-direction: column;
        gap: var(--pc-space-1);
        padding: var(--pc-space-2);
        border: 1px solid var(--pc-border);
        border-radius: var(--pc-radius-md);
        background: var(--pc-surface-raised);
        box-shadow: var(--pc-shadow-lg);
        min-width: 10rem;
        z-index: var(--pc-z-overlay);
      }
      .overflow[open] .overflow-content {
        display: flex;
      }
    `,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PcToolbarComponent {
  readonly ariaLabel = input.required<string>();
  readonly loading = input(false);
  readonly disabled = input(false);

  private readonly elementRef: ElementRef<HTMLElement> = inject(ElementRef);

  onKeydown(event: KeyboardEvent): void {
    const key = event.key;
    if (
      key !== 'ArrowRight' &&
      key !== 'ArrowDown' &&
      key !== 'ArrowLeft' &&
      key !== 'ArrowUp' &&
      key !== 'Home' &&
      key !== 'End'
    )
      return;

    // Leave these keys alone when focus is in a control that owns them. A toolbar navigates its controls with
    // arrows, but inside a text field the same keys move the caret, and inside a select they change the value —
    // so stealing them would make the search slot this component advertises impossible to type in, and a select
    // in the filters slot impossible to operate without a mouse.
    if (this.ownsArrowKeys(event.target)) return;

    const focusables = Array.from(
      this.elementRef.nativeElement.querySelectorAll<HTMLElement>(
        'button:not([disabled]), a[href], input:not([disabled]), select:not([disabled]), [tabindex]:not([tabindex="-1"]), summary',
      ),
      // Exclude descendants hidden inside a closed <details> (or otherwise not rendered): focusing them is a no-op in
      // real browsers, which would silently break wrap-around navigation.
    ).filter((el) => el.offsetParent !== null);
    if (focusables.length === 0) return;

    const active = document.activeElement as HTMLElement | null;
    const currentIndex = active ? focusables.indexOf(active) : -1;
    let targetIndex: number;
    switch (key) {
      case 'ArrowRight':
      case 'ArrowDown':
        targetIndex = currentIndex === -1 ? 0 : (currentIndex + 1) % focusables.length;
        break;
      case 'ArrowLeft':
      case 'ArrowUp':
        targetIndex = currentIndex === -1 ? 0 : (currentIndex - 1 + focusables.length) % focusables.length;
        break;
      case 'Home':
        targetIndex = 0;
        break;
      default:
        targetIndex = focusables.length - 1;
    }

    event.preventDefault();
    focusables[targetIndex].focus();
  }

  /**
   * Whether the focused element interprets arrow/Home/End keys itself: any `<select>` or `<textarea>`, and the
   * text-entry `<input>` types. Checkbox, radio and button inputs are excluded deliberately — they do not move a
   * caret, so roving navigation is right for them.
   */
  private ownsArrowKeys(target: EventTarget | null): boolean {
    if (!(target instanceof HTMLElement)) return false;

    const tag = target.tagName;
    if (tag === 'SELECT' || tag === 'TEXTAREA') return true;
    if (target.isContentEditable) return true;
    if (tag !== 'INPUT') return false;

    const type = (target as HTMLInputElement).type;
    return type !== 'checkbox' && type !== 'radio' && type !== 'button' && type !== 'submit' && type !== 'reset';
  }
}
