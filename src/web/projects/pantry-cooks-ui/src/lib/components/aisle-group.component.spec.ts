import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';

import { PcAisleGroupComponent } from './aisle-group.component';
import { PcCheckRowComponent } from './check-row.component';

@Component({
  imports: [PcAisleGroupComponent, PcCheckRowComponent],
  template: `<pc-aisle-group name="Produce">
    <pc-check-row label="Fresh ginger" quantity="1 knob" />
    <pc-check-row label="Cilantro" quantity="1 bunch" />
  </pc-aisle-group>`,
})
class HostComponent {}

describe('PcAisleGroupComponent', () => {
  it('groups its rows under the aisle name, and names the group by it', () => {
    const fixture = TestBed.createComponent(HostComponent);
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    const group = el.querySelector('[role="group"]')!;
    expect(el.querySelector('#' + group.getAttribute('aria-labelledby'))!.textContent).toBe('Produce');
    expect(group.querySelectorAll('pc-check-row').length).toBe(2);
  });

  it('draws the name in capitals without changing its words', () => {
    const fixture = TestBed.createComponent(HostComponent);
    fixture.detectChanges();
    document.body.appendChild(fixture.nativeElement);
    const name = (fixture.nativeElement as HTMLElement).querySelector('.name')!;
    expect(getComputedStyle(name).textTransform).toBe('uppercase');
    expect(name.textContent).toBe('Produce');
    (fixture.nativeElement as HTMLElement).remove();
  });
});
