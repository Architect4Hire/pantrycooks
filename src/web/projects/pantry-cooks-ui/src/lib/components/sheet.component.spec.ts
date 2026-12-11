import { Component } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';

import { PcRuledListComponent } from './ruled-list.component';
import { PcSheetComponent } from './sheet.component';

@Component({
  imports: [PcSheetComponent, PcRuledListComponent],
  template: `<pc-sheet>
    <h3>Ingredients</h3>
    <ul pcRuledList>
      <li>1 lb ground beef</li>
      <li>1 tsp salt</li>
    </ul>
    <h3>Method</h3>
    <ol pcRuledList>
      <li>Form the mixture into patties.</li>
      <li>Cook until done.</li>
    </ol>
  </pc-sheet>`,
})
class HostComponent {}

const TOKENS: Readonly<Record<string, string>> = {
  '--pc-surface-subtle': 'rgb(244, 239, 229)',
  '--pc-surface': 'rgb(255, 255, 255)',
  '--pc-border-strong': 'rgb(213, 201, 180)',
  '--pc-tone': 'rgb(31, 122, 68)',
  '--pc-tone-soft': 'rgb(225, 241, 228)',
  '--pc-tone-text': 'rgb(31, 122, 68)',
  '--pc-space-2': '8px',
  '--pc-space-5': '20px',
  '--pc-space-6': '24px',
  '--pc-radius-lg': '16px',
  '--pc-radius-xl': '20px',
  '--pc-radius-full': '999px',
  '--pc-text-muted': 'rgb(99, 90, 80)',
  '--pc-text': 'rgb(19, 38, 43)',
};

/**
 * Paper, as near as a test can get: a test cannot switch to print media, so this applies every rule the document
 * holds under `@media print` to the screen where it stands, so the cascade keeps its order, and returns what
 * puts it back.
 */
function onPaper(): () => void {
  const printed = Array.from(document.styleSheets)
    .flatMap((sheet) => Array.from(sheet.cssRules))
    .filter((rule): rule is CSSMediaRule => rule instanceof CSSMediaRule && rule.media.mediaText === 'print');
  for (const rule of printed) rule.media.mediaText = 'all';
  return () => printed.forEach((rule) => (rule.media.mediaText = 'print'));
}

let fixture: ComponentFixture<HostComponent>;
let el: HTMLElement;

const sheet = (): HTMLElement => el.querySelector('pc-sheet')!;
const items = (list: string): HTMLElement[] => Array.from(el.querySelectorAll<HTMLElement>(`${list} > li`));

describe('PcSheetComponent', () => {
  beforeEach(() => {
    for (const [name, value] of Object.entries(TOKENS)) document.documentElement.style.setProperty(name, value);

    fixture = TestBed.createComponent(HostComponent);
    el = fixture.nativeElement;
    // Attached, because a detached element has no computed layout.
    document.body.appendChild(el);
    fixture.detectChanges();
  });

  afterEach(() => {
    for (const name of Object.keys(TOKENS)) document.documentElement.style.removeProperty(name);
    el.remove();
  });

  it('is paper with a picture-book edge: a chunky outline and a hard edge under it, from semantic tokens', () => {
    const style = getComputedStyle(sheet());

    expect(style.display).toBe('block');
    expect(style.backgroundColor).toBe(TOKENS['--pc-surface-subtle']);
    expect(style.borderTopColor).toBe(TOKENS['--pc-border-strong']);
    expect(style.borderTopWidth).toBe('2px');
    expect(style.borderTopLeftRadius).toBe('20px');
    // Hard, not blurred: an offset with no spread of blur, in the same colour as the edge.
    expect(style.boxShadow).toBe('rgb(213, 201, 180) 0px 4px 0px 0px');
  });

  it('draws one margin rule down its left, clear of the content, as decoration only', () => {
    const rule = getComputedStyle(sheet(), '::before');

    expect(rule.position).toBe('absolute');
    expect(rule.width).toBe('2px');
    expect(rule.backgroundColor).toBe(TOKENS['--pc-border-strong']);
    expect(rule.pointerEvents).toBe('none');
    // The content starts to the right of the rule, not under it.
    const content = el.querySelector('h3')!.getBoundingClientRect().left;
    const edge = sheet().getBoundingClientRect().left;
    expect(content - edge).toBeGreaterThan(parseFloat(getComputedStyle(sheet()).paddingLeft) - 1);
    expect(parseFloat(getComputedStyle(sheet()).paddingLeft)).toBeGreaterThan(36);
  });

  it('punches holes down the margin, clear of the content and of the pointer, as decoration only', () => {
    const holes = getComputedStyle(sheet(), '::after');

    expect(holes.position).toBe('absolute');
    expect(holes.pointerEvents).toBe('none');
    // A tile of rings repeated down the left, the ring the surface behind the sheet so it reads as a hole.
    expect(holes.backgroundImage).toContain('radial-gradient');
    expect(holes.backgroundImage).toContain(TOKENS['--pc-surface']);
    expect(holes.backgroundRepeat).toBe('repeat-y');
  });

  it('is its rows on paper: no outline, fill, shadow, margin rule or holes (PC-166)', () => {
    const off = onPaper();
    try {
      const style = getComputedStyle(sheet());
      expect(style.borderTopWidth).toBe('0px');
      expect(style.boxShadow).toBe('none');
      expect(style.backgroundColor).toBe('rgba(0, 0, 0, 0)');
      expect(style.paddingLeft).toBe('0px');
      expect(getComputedStyle(sheet(), '::before').display).toBe('none');
      expect(getComputedStyle(sheet(), '::after').display).toBe('none');
    } finally {
      off();
    }
  });

  it('holds what it is given and adds nothing to what a screen reader hears', () => {
    expect(sheet().getAttribute('role')).toBeNull();
    expect(sheet().getAttribute('aria-label')).toBeNull();
    expect(Array.from(sheet().querySelectorAll('h3')).map((h) => h.textContent)).toEqual(['Ingredients', 'Method']);
  });

  describe('ruled list', () => {
    it('keeps the consumer’s own list, named a list for assistive technology', () => {
      expect(el.querySelector('ul[pcRuledList]')!.getAttribute('role')).toBe('list');
      expect(el.querySelector('ol[pcRuledList]')!.getAttribute('role')).toBe('list');
      expect(items('ul')).toHaveSize(2);
      expect(items('ol')).toHaveSize(2);
    });

    it('rules under every row with a dashed line, the last included, and shows no browser bullet', () => {
      for (const row of [...items('ul'), ...items('ol')]) {
        const style = getComputedStyle(row);
        expect(style.borderBottomWidth).withContext(row.textContent!).toBe('2px');
        expect(style.borderBottomStyle).toBe('dashed');
        expect(style.borderBottomColor).toBe(TOKENS['--pc-border-strong']);
      }
      expect(getComputedStyle(el.querySelector('ul')!).listStyleType).toBe('none');
    });

    it('marks a plain list’s rows with a round dot in the tool’s colour', () => {
      for (const row of items('ul')) {
        const dot = getComputedStyle(row, '::before');
        expect(dot.borderTopLeftRadius).toBe('999px');
        expect(dot.backgroundColor).toBe(TOKENS['--pc-tone']);
        expect(dot.width).toBe(dot.height);
      }
    });

    it('numbers an ordered list in round badges in the margin, from a counter, in the tool’s soft fill', () => {
      // A computed `content` keeps the counter unresolved, so what is checked is the wiring: every row counts
      // once on the list's own counter and prints it before its text.
      for (const row of items('ol')) {
        expect(getComputedStyle(row).counterIncrement).toBe('pc-ruled 1');
        expect(getComputedStyle(row, '::before').content).toBe('counter(pc-ruled)');
      }
      expect(getComputedStyle(el.querySelector('ol')!).counterReset).toBe('pc-ruled 0');
      const badge = getComputedStyle(items('ol')[0], '::before');
      expect(badge.backgroundColor).toBe(TOKENS['--pc-tone-soft']);
      expect(badge.color).toBe(TOKENS['--pc-tone-text']);
      expect(badge.borderTopLeftRadius).toBe('999px');
      expect(badge.width).toBe(badge.height);
      // A plain list's mark is a dot, never a number.
      expect(getComputedStyle(items('ul')[0], '::before').content).not.toContain('counter');
    });

    it('shows a row’s own number when it carries one, for a numbering that runs on across lists', () => {
      const row = items('ol')[1];
      row.setAttribute('value', '7');

      // The row's `value` is what is drawn, and the ordinal HTML gives it; a row without one keeps the count.
      // Unlike a counter, `attr()` is resolved in the computed style, so this reads the number actually drawn.
      expect(getComputedStyle(row, '::before').content).toBe('"7"');
      expect((row as HTMLLIElement).value).toBe(7);
      expect(getComputedStyle(items('ol')[0], '::before').content).toBe('counter(pc-ruled)');
    });

    it('prints its dots as outlines and its numbers in ink, which print where a fill would not (PC-166)', () => {
      const off = onPaper();
      try {
        for (const row of [...items('ul'), ...items('ol')]) {
          expect(getComputedStyle(row).borderBottomWidth).withContext(row.textContent!).toBe('1px');
          expect(getComputedStyle(row).breakInside).toBe('avoid');
        }
        const dot = getComputedStyle(items('ul')[0], '::before');
        expect(dot.backgroundColor).toBe('rgba(0, 0, 0, 0)');
        expect(dot.borderTopWidth).toBe('4px');
        expect(dot.borderTopColor).toBe(TOKENS['--pc-text']);
        expect(dot.width).toBe(dot.height);
        const number = getComputedStyle(items('ol')[0], '::before');
        expect(number.backgroundColor).toBe('rgba(0, 0, 0, 0)');
        expect(number.color).toBe(TOKENS['--pc-text']);
        expect(number.content).toBe('counter(pc-ruled)');
      } finally {
        off();
      }
    });

    it('lets a long row wrap with its rule under the last line', () => {
      const row = items('ul')[0];
      row.textContent = 'word '.repeat(80);
      row.parentElement!.style.width = '240px';

      expect(row.getBoundingClientRect().height).toBeGreaterThan(60);
      expect(getComputedStyle(row).borderBottomWidth).toBe('2px');
    });
  });
});
