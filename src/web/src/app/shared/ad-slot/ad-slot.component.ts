import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  ElementRef,
  Injector,
  afterNextRender,
  inject,
  input,
  signal,
  viewChild,
} from '@angular/core';
import { DomSanitizer, SafeResourceUrl } from '@angular/platform-browser';

import { AdSlot } from '../../models/ad.models';
import { AdLoader, AdTurn } from './ad-loader';

/** The room the wide size needs. The stylesheet's container query is the same number. */
const WIDE_PX = 728;

/**
 * One display ad (MN-01, RP.4.7): the **only** thing in PantryCooks that draws one, and the only template with an
 * `<iframe>` in it, which the page contract's `ad-slot` rule holds.
 *
 * **It moves nothing.** Its height is in the stylesheet and so in the server's page: 250px of room for a 300×250 ad, or
 * 90px for a 728×90 where the column is wide enough. An ad that never comes leaves its space, and one that would grow is
 * clipped.
 *
 * **It tells the ad its slot and its size, and nothing else.** The frame is a document of its own on another domain:
 * `sandbox` without `allow-same-origin` gives it no storage and no reach into this page, and without
 * `allow-top-navigation` it cannot take the reader away unasked; `credentialless` has its requests carry no cookie, where
 * the browser knows the word; `referrerpolicy` keeps the page's address from it. No diet, allergen or account is here to
 * be passed on.
 *
 * Not on paper, and not where there is no JavaScript to fill it.
 */
@Component({
  selector: 'pc-ad-slot',
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './ad-slot.component.html',
  styleUrl: './ad-slot.component.scss',
})
export class AdSlotComponent {
  readonly slot = input.required<AdSlot>();

  protected readonly frame = signal<SafeResourceUrl | null>(null);

  private readonly box = viewChild.required<ElementRef<HTMLElement>>('box');
  private readonly loader = inject(AdLoader);
  private readonly sanitizer = inject(DomSanitizer);
  private readonly injector = inject(Injector);
  private turn: AdTurn | null = null;
  private asked = false;

  constructor() {
    afterNextRender(() => {
      this.turn = this.loader.watch(this.box().nativeElement, () => this.fill());
    });
    inject(DestroyRef).onDestroy(() => this.turn?.stop());
  }

  private fill(): void {
    const size = this.box().nativeElement.parentElement!.clientWidth >= WIDE_PX ? '728x90' : '300x250';

    // The address is the server's own, checked again when it was decoded; nothing a person typed is ever in it.
    this.frame.set(this.sanitizer.bypassSecurityTrustResourceUrl(`${this.slot().frameUrl}&size=${size}`));
    afterNextRender(() => (this.asked = true), { injector: this.injector });
  }

  /** The frame has loaded. An empty frame says so too, as it is put in the page and before it has an address. */
  protected arrived(): void {
    if (this.asked) this.turn?.done();
  }
}
