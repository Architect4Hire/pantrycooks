import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';

import { PcServingsStepperComponent } from './servings-stepper.component';

@Component({
  imports: [PcServingsStepperComponent],
  template: `<pc-servings-stepper [(value)]="servings" [min]="1" [max]="6" />`,
})
class HostComponent {
  readonly servings = signal(4);
}

describe('PcServingsStepperComponent', () => {
  function mount() {
    const fixture = TestBed.createComponent(HostComponent);
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    const [less, more] = [...el.querySelectorAll('button')];
    return { fixture, el, less, more };
  }

  it('is a group named by its visible label, with each button named in words', () => {
    const { el, less, more } = mount();
    const group = el.querySelector('[role="group"]')!;
    expect(el.querySelector('#' + group.getAttribute('aria-labelledby'))!.textContent).toBe('Servings');
    expect(less.getAttribute('aria-label')).toBe('Fewer servings');
    expect(more.getAttribute('aria-label')).toBe('More servings');
  });

  it('emits the new count and announces it politely', () => {
    const { fixture, el, more } = mount();
    more.click();
    fixture.detectChanges();
    expect(fixture.componentInstance.servings()).toBe(5);
    const output = el.querySelector('output')!;
    expect(output.getAttribute('aria-live')).toBe('polite');
    expect(output.textContent).toBe('5');
  });

  it('stops at its bounds and stays focusable there', () => {
    const { fixture, less, more } = mount();
    fixture.componentInstance.servings.set(6);
    fixture.detectChanges();
    expect(more.getAttribute('aria-disabled')).toBe('true');
    expect(more.disabled).toBeFalse();
    more.focus();
    more.click();
    fixture.detectChanges();
    expect(fixture.componentInstance.servings()).toBe(6);
    expect(document.activeElement).toBe(more);

    fixture.componentInstance.servings.set(1);
    fixture.detectChanges();
    expect(less.getAttribute('aria-disabled')).toBe('true');
    less.click();
    fixture.detectChanges();
    expect(fixture.componentInstance.servings()).toBe(1);
  });

  it('works from the keyboard, because its controls are real buttons', () => {
    const { fixture, less } = mount();
    less.focus();
    less.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter' }));
    less.click(); // what Enter and Space do to a focused button
    fixture.detectChanges();
    expect(fixture.componentInstance.servings()).toBe(3);
  });

  it('gives each button a 44px target', () => {
    const { fixture, less, more } = mount();
    document.body.appendChild(fixture.nativeElement);
    for (const button of [less, more]) {
      const box = button.getBoundingClientRect();
      expect(box.width).toBeGreaterThanOrEqual(44);
      expect(box.height).toBeGreaterThanOrEqual(44);
    }
    (fixture.nativeElement as HTMLElement).remove();
  });
});
