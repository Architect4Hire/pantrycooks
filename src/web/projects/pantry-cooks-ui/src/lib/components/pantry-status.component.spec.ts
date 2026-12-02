import { TestBed } from '@angular/core/testing';

import { PC_PANTRY_STATUS_WORDS, PcPantryStatus, PcPantryStatusComponent } from './pantry-status.component';

describe('PcPantryStatusComponent', () => {
  function mount(status: PcPantryStatus, label = ''): HTMLElement {
    const fixture = TestBed.createComponent(PcPantryStatusComponent);
    fixture.componentRef.setInput('status', status);
    fixture.componentRef.setInput('label', label);
    fixture.detectChanges();
    return fixture.nativeElement as HTMLElement;
  }

  it('says every state in a word and a glyph of its own, never colour alone', () => {
    const glyphs = new Set<string>();
    for (const status of ['have', 'low', 'missing', 'always'] as const) {
      const el = mount(status);
      expect(el.getAttribute('data-status')).toBe(status);
      expect(el.querySelector('.word')!.textContent).toBe(PC_PANTRY_STATUS_WORDS[status]);
      const glyph = el.querySelector('.glyph')!;
      expect(glyph.getAttribute('aria-hidden')).toBe('true');
      glyphs.add(glyph.textContent!.trim());
    }
    expect(glyphs.size).toBe(4);
  });

  it("replaces the state's word with a more particular one and keeps its glyph", () => {
    const el = mount('have', 'In fridge');
    expect(el.textContent).toContain('In fridge');
    expect(el.querySelector('.glyph')!.textContent).toBe('✓');
  });

  it('draws each state on its own fixed status tokens', () => {
    const page = document.createElement('div');
    page.setAttribute('data-pc-theme', 'light');
    document.body.appendChild(page);
    const colours = new Set<string>();
    for (const status of ['have', 'low', 'missing', 'always'] as const) {
      const el = mount(status);
      page.appendChild(el);
      const style = getComputedStyle(el);
      const probe = document.createElement('span');
      probe.style.color = `var(--pc-status-${status}-text)`;
      page.appendChild(probe);
      expect(style.color).toBe(getComputedStyle(probe).color);
      colours.add(style.backgroundColor);
    }
    expect(colours.size).toBe(4);
    page.remove();
  });
});
