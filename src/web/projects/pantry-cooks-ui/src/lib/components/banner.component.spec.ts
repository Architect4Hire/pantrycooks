import { Component, signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';

import { PcBannerComponent } from './banner.component';

@Component({
  imports: [PcBannerComponent],
  template: `<p id="page">The page under it</p>
    @if (shown()) {
      <pc-banner [heading]="heading()" [headingLevel]="level()">
        We use cookies to keep you signed in.
        <div pcBannerActions>
          <button id="accept" type="button">Accept all</button>
          <button id="reject" type="button">Reject all</button>
        </div>
      </pc-banner>
    }`,
})
class HostComponent {
  readonly shown = signal(true);
  readonly heading = signal('Your privacy choices');
  readonly level = signal<2 | 3>(2);
}

let fixture: ComponentFixture<HostComponent>;
let el: HTMLElement;

const banner = (): HTMLElement | null => el.querySelector('pc-banner');

describe('PcBannerComponent', () => {
  beforeEach(() => {
    fixture = TestBed.createComponent(HostComponent);
    el = fixture.nativeElement;
    document.body.appendChild(el);
    fixture.detectChanges();
  });

  afterEach(() => {
    el.remove();
    document.documentElement.removeAttribute('data-pc-banner');
  });

  it('is a region named by its own heading', () => {
    expect(banner()!.getAttribute('role')).toBe('region');
    expect(banner()!.getAttribute('aria-label')).toBe('Your privacy choices');
    expect(banner()!.querySelector('h2')!.textContent).toContain('Your privacy choices');
  });

  it('renders its heading at the level the page asks for', () => {
    fixture.componentInstance.level.set(3);
    fixture.detectChanges();

    expect(banner()!.querySelector('h2')).toBeNull();
    expect(banner()!.querySelector('h3')!.textContent).toContain('Your privacy choices');
  });

  it('projects the body and the actions, in the order they were given', () => {
    expect(banner()!.textContent).toContain('We use cookies to keep you signed in.');

    const actions = Array.from(banner()!.querySelectorAll<HTMLButtonElement>('[pcBannerActions] button'));
    expect(actions.map((action) => action.id)).toEqual(['accept', 'reject']);
  });

  it('is not a dialog: it traps nothing, hides nothing and draws no close control', () => {
    // A visitor may read, scroll and click past it, and a crawler reads the page under it.
    expect(banner()!.getAttribute('role')).not.toBe('dialog');
    expect(banner()!.getAttribute('aria-modal')).toBeNull();
    expect(el.querySelector('#page')!.getAttribute('aria-hidden')).toBeNull();
    expect(el.querySelector('#page')!.hasAttribute('inert')).toBe(false);

    // Dismissing a question is not answering it, so the bar offers no way to.
    expect(banner()!.querySelectorAll('button').length).toBe(2);
  });

  it('sits at the foot of the window and leaves nothing behind when it goes', () => {
    expect(getComputedStyle(banner()!).position).toBe('fixed');

    // While it holds the foot of the window, scrolling to a focused control stops above it (WCAG 2.2, 2.4.11).
    expect(document.documentElement.hasAttribute('data-pc-banner')).toBe(true);

    fixture.componentInstance.shown.set(false);
    fixture.detectChanges();
    expect(banner()).toBeNull();
    expect(document.documentElement.hasAttribute('data-pc-banner')).toBe(false);
  });
});
