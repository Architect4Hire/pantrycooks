import { TestBed } from '@angular/core/testing';

import { PcTokenChipComponent, PcTokenChipKind } from './token-chip.component';

describe('PcTokenChipComponent', () => {
  function mount(kind: PcTokenChipKind, label: string, removeLabel = '') {
    const fixture = TestBed.createComponent(PcTokenChipComponent);
    fixture.componentRef.setInput('label', label);
    fixture.componentRef.setInput('kind', kind);
    fixture.componentRef.setInput('removeLabel', removeLabel);
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    let removed = 0;
    fixture.componentInstance.removed.subscribe(() => removed++);
    return { el, button: el.querySelector('button')!, removed: () => removed };
  }

  it('says what the filter does, in words and a glyph', () => {
    const include = mount('include', 'chicken').el;
    expect(include.querySelector('.text')!.textContent!.replace(/\s+/g, ' ').trim()).toBe('Including + chicken');
    const exclude = mount('exclude', 'mushrooms').el;
    expect(exclude.querySelector('.glyph')!.textContent).toBe('−');
    expect(exclude.querySelector('.pc-sr-only')!.textContent!.trim()).toBe('Excluding');
    expect(mount('active', 'Gluten-free').el.querySelector('.glyph')).toBeNull();
  });

  it('names its remove button by the filter, and says when it is pressed', () => {
    const { button, removed } = mount('active', 'Gluten-free');
    expect(button.getAttribute('aria-label')).toBe('Remove filter: Gluten-free');
    button.click();
    expect(removed()).toBe(1);
    expect(mount('include', 'chicken', 'Stop including chicken').button.getAttribute('aria-label')).toBe(
      'Stop including chicken',
    );
  });

  it('gives the remove button a 44px target', () => {
    const { el, button } = mount('include', 'chicken');
    document.body.appendChild(el);
    expect(button.getBoundingClientRect().width).toBeGreaterThanOrEqual(44);
    // The button itself, not only the chip around it: the chip's border once left it at 42px.
    expect(button.getBoundingClientRect().height).toBeGreaterThanOrEqual(44);
    expect(el.getBoundingClientRect().height).toBeGreaterThanOrEqual(44);
    expect(el.getBoundingClientRect().height).toBeLessThan(47);
    el.remove();
  });
});
