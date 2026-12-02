import { Type, reflectComponentType } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { Meta } from '@angular/platform-browser';
import * as ui from '@pantry-cooks/ui';

import { ShowcaseComponent } from './showcase.component';

/** Every component `@pantry-cooks/ui` exports, with the selector it is used by. */
const LIBRARY_COMPONENTS = Object.entries(ui)
  .filter(([, value]) => typeof value === 'function')
  .map(([name, value]) => ({ name, mirror: reflectComponentType(value as Type<unknown>) }))
  .filter((entry): entry is { name: string; mirror: NonNullable<typeof entry.mirror> } => entry.mirror !== null);

describe('ShowcaseComponent', () => {
  function mount() {
    const fixture = TestBed.createComponent(ShowcaseComponent);
    fixture.detectChanges();
    return { fixture, el: fixture.nativeElement as HTMLElement };
  }

  afterEach(() => document.documentElement.removeAttribute('data-pc-theme'));

  it('renders every component the library exports', () => {
    const { el } = mount();
    expect(LIBRARY_COMPONENTS.length).toBeGreaterThan(60);
    const missing = LIBRARY_COMPONENTS.filter(
      ({ mirror }) => !mirror.selector.split(',').some((selector) => el.querySelector(selector.trim()) !== null),
    ).map(({ name }) => name);
    expect(missing).withContext('components with no example on the showcase').toEqual([]);
  });

  it('has one h1, from its page head, and starts every section at h2', () => {
    const { el } = mount();
    const h1s = el.querySelectorAll('h1');
    expect(h1s.length).toBe(1);
    expect(h1s[0].closest('pc-page-head')).not.toBeNull();
    expect(h1s[0].textContent).toContain('Design system');
    for (const section of el.querySelectorAll(':scope .showcase > section')) {
      expect(section.firstElementChild?.tagName).withContext(section.id).toBe('H2');
    }
  });

  it('is never indexed', () => {
    mount();
    expect(TestBed.inject(Meta).getTag('name="robots"')?.content).toBe('noindex, nofollow');
  });

  it('switches the theme on the page root', () => {
    const { fixture, el } = mount();
    const dark = [...el.querySelectorAll<HTMLButtonElement>('pc-page-head pc-segmented button')].find(
      (button) => button.textContent?.trim() === 'Dark',
    )!;
    dark.click();
    fixture.detectChanges();
    expect(document.documentElement.getAttribute('data-pc-theme')).toBe('dark');
    expect(dark.getAttribute('aria-pressed')).toBe('true');
  });

  it('shows the four pantry statuses and the four area tones', () => {
    const { el } = mount();
    const statuses = new Set([...el.querySelectorAll('pc-pantry-status')].map((s) => s.getAttribute('data-status')));
    expect([...statuses].sort()).toEqual(['always', 'have', 'low', 'missing']);
    const tones = [...el.querySelectorAll('[data-pc-tone]')].map((t) => t.getAttribute('data-pc-tone'));
    expect(tones).toEqual(['basil', 'orange', 'amber', 'tomato']);
  });

  it('removes a filter token when its remove button is pressed', () => {
    const { fixture, el } = mount();
    const before = el.querySelectorAll('pc-token-chip').length;
    el.querySelector<HTMLButtonElement>('pc-token-chip button')!.click();
    fixture.detectChanges();
    expect(el.querySelectorAll('pc-token-chip').length).toBe(before - 1);
  });
});
