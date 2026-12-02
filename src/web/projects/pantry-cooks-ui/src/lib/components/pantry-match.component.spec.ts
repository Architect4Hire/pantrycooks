import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';

import { PcPantryMatchComponent } from './pantry-match.component';

@Component({
  imports: [PcPantryMatchComponent],
  template: `<pc-pantry-match [have]="9" [need]="12" [missing]="missing" [low]="low">
    <button pcPantryMatchAction type="button">Add 3 missing to list</button>
  </pc-pantry-match>`,
})
class HostComponent {
  missing = ['fresh ginger', 'heavy cream', 'cilantro'];
  low = ['ground cumin'];
}

describe('PcPantryMatchComponent', () => {
  it('says how many of the ingredients the household has, as a sentence and a named bar', () => {
    const fixture = TestBed.createComponent(HostComponent);
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;

    expect(el.querySelector('section')!.getAttribute('aria-label')).toBe('Pantry match');
    expect(el.querySelector('.title')!.textContent).toBe('You have 9 of 12 ingredients');
    const bar = el.querySelector('[role="progressbar"]')!;
    expect(bar.getAttribute('aria-label')).toBe('Ingredients in your pantry');
    expect(bar.getAttribute('aria-valuetext')).toBe('9 of 12');
  });

  it('lists the missing and running-low lines by name beside their statuses', () => {
    const fixture = TestBed.createComponent(HostComponent);
    fixture.detectChanges();
    const lines = [...(fixture.nativeElement as HTMLElement).querySelectorAll('.lines li')];

    expect(lines.length).toBe(2);
    expect(lines[0].querySelector('pc-pantry-status')!.getAttribute('data-status')).toBe('missing');
    expect(lines[0].textContent).toContain('fresh ginger, heavy cream, cilantro');
    expect(lines[1].querySelector('pc-pantry-status')!.getAttribute('data-status')).toBe('low');
    expect(lines[1].textContent).toContain('ground cumin');
  });

  it('places the projected action and draws no list when nothing is missing or low', () => {
    const fixture = TestBed.createComponent(HostComponent);
    fixture.componentInstance.missing = [];
    fixture.componentInstance.low = [];
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;

    expect(el.querySelector('.lines')).toBeNull();
    expect(el.querySelector('.action button')!.textContent).toBe('Add 3 missing to list');
  });
});
