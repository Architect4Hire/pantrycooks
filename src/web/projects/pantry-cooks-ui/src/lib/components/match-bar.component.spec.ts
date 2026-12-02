import { TestBed } from '@angular/core/testing';

import { PcMatchBarComponent, drawnFraction } from './match-bar.component';

describe('PcMatchBarComponent', () => {
  function mount(have: number, need: number, toBuy: number): HTMLElement {
    const fixture = TestBed.createComponent(PcMatchBarComponent);
    fixture.componentRef.setInput('have', have);
    fixture.componentRef.setInput('need', need);
    fixture.componentRef.setInput('toBuy', toBuy);
    fixture.detectChanges();
    return fixture.nativeElement as HTMLElement;
  }

  it("prints the server's three figures and names the bar with the same sentence", () => {
    const el = mount(9, 12, 3);
    expect(el.querySelector('.have')!.textContent).toBe('You have 9 of 12');
    expect(el.querySelector('.buy')!.textContent).toBe('3 to buy');
    const bar = el.querySelector('[role="progressbar"]')!;
    expect(bar.getAttribute('aria-label')).toBe('You have 9 of 12 ingredients');
    expect(bar.getAttribute('aria-valuenow')).toBe('9');
    expect(bar.getAttribute('aria-valuemax')).toBe('12');
    expect(bar.getAttribute('aria-valuetext')).toBe('9 of 12');
  });

  it('is good at three quarters and over, and neutral below', () => {
    expect(mount(9, 12, 3).hasAttribute('data-good')).toBeTrue();
    expect(mount(8, 12, 4).hasAttribute('data-good')).toBeFalse();
  });

  it('never draws past the ends, and draws nothing for a recipe with no need', () => {
    expect(drawnFraction(14, 12)).toBe(1);
    expect(drawnFraction(-1, 12)).toBe(0);
    expect(drawnFraction(3, 0)).toBe(0);
  });
});
