import { Component, signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';

import { PcConsentBarComponent, PcConsentBarPlacement } from './consent-bar.component';

@Component({
  imports: [PcConsentBarComponent],
  template: `
    @if (shown()) {
      <pc-consent-bar heading="Your privacy choices" [placement]="placement()">
        <p>We count visits anonymously unless you say otherwise.</p>
        <button pcConsentBarActions type="button">Accept all</button>
        <button pcConsentBarActions type="button">Reject all</button>
      </pc-consent-bar>
    }
    <button type="button" id="after">After</button>
  `,
})
class HostComponent {
  readonly shown = signal(true);
  readonly placement = signal<PcConsentBarPlacement>('viewport');
}

let fixture: ComponentFixture<HostComponent>;

async function mount(placement: PcConsentBarPlacement = 'viewport'): Promise<HTMLElement> {
  fixture = TestBed.createComponent(HostComponent);
  fixture.componentInstance.placement.set(placement);
  fixture.detectChanges();
  await fixture.whenStable();
  return (fixture.nativeElement as HTMLElement).querySelector('pc-consent-bar')!;
}

describe('PcConsentBarComponent', () => {
  const root = document.documentElement;
  afterEach(() => {
    fixture?.destroy();
    root.style.scrollPaddingBottom = '';
  });

  it('is a region named by its heading, with the projected words and actions in reading order', async () => {
    const bar = await mount();

    expect(bar.getAttribute('role')).toBe('region');
    const heading = bar.querySelector('h2')!;
    expect(heading.textContent?.trim()).toBe('Your privacy choices');
    expect(bar.getAttribute('aria-labelledby')).toBe(heading.id);
    const buttons = [...bar.querySelectorAll('button')].map((button) => button.textContent?.trim());
    expect(buttons).toEqual(['Accept all', 'Reject all']);
    expect(bar.querySelector('.body p')).not.toBeNull();
  });

  it('is not a modal: it traps nothing, and the page behind is still reachable', async () => {
    const bar = await mount();

    expect(bar.getAttribute('aria-modal')).toBeNull();
    const after = document.getElementById('after') as HTMLButtonElement;
    after.focus();
    expect(document.activeElement).toBe(after);
  });

  it('is held to the bottom of the window and keeps focused content clear of itself', async () => {
    const bar = await mount();

    expect(getComputedStyle(bar).position).toBe('fixed');
    const height = Math.ceil(bar.getBoundingClientRect().height);
    expect(height).toBeGreaterThan(0);
    expect(root.style.scrollPaddingBottom).toBe(`${height}px`);
  });

  it('puts the scroll padding back when it goes', async () => {
    root.style.scrollPaddingBottom = '7px';
    await mount();
    expect(root.style.scrollPaddingBottom).not.toBe('7px');

    fixture.componentInstance.shown.set(false);
    fixture.detectChanges();

    expect(root.style.scrollPaddingBottom).toBe('7px');
  });

  it('inline, it stands where it is drawn and leaves the document alone', async () => {
    const bar = await mount('inline');

    expect(getComputedStyle(bar).position).toBe('static');
    expect(root.style.scrollPaddingBottom).toBe('');
  });
});
