import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';

import { PcPlanDayComponent } from './plan-day.component';

@Component({
  imports: [PcPlanDayComponent],
  template: `<pc-plan-day day="Mon" dayName="Monday" [note]="note()" [today]="today()" [empty]="empty()">
    <a href="/recipes/chicken-tikka-masala">Chicken tikka masala</a>
  </pc-plan-day>`,
})
class HostComponent {
  readonly note = signal('Today');
  readonly today = signal(true);
  readonly empty = signal(false);
}

describe('PcPlanDayComponent', () => {
  function mount() {
    const fixture = TestBed.createComponent(HostComponent);
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    return { fixture, el, day: el.querySelector('pc-plan-day')! };
  }

  it('says the day in full to a screen reader and shows it short', () => {
    const { el } = mount();
    expect(el.querySelector('.day [aria-hidden="true"]')!.textContent).toBe('Mon');
    expect(el.querySelector('.day .pc-sr-only')!.textContent).toBe('Monday');
  });

  it('marks today as the current date', () => {
    const { fixture, day } = mount();
    expect(day.getAttribute('aria-current')).toBe('date');
    expect(day.hasAttribute('data-today')).toBeTrue();
    fixture.componentInstance.today.set(false);
    fixture.detectChanges();
    expect(day.hasAttribute('aria-current')).toBeFalse();
  });

  it('projects the meal and prints the note, and draws an empty day apart', () => {
    const { fixture, el, day } = mount();
    expect(el.querySelector('.meal a')!.textContent).toBe('Chicken tikka masala');
    expect(el.querySelector('.note')!.textContent).toBe('Today');
    fixture.componentInstance.empty.set(true);
    fixture.componentInstance.note.set('');
    fixture.detectChanges();
    expect(day.hasAttribute('data-empty')).toBeTrue();
    expect(el.querySelector('.note')).toBeNull();
  });
});
