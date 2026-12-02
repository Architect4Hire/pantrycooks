import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';

import { PcSwitchComponent } from './switch.component';

@Component({
  imports: [PcSwitchComponent],
  template: `<pc-switch
    label="Cook from my pantry"
    description="Rank by what you already have"
    [(checked)]="on"
    [disabled]="disabled()"
  />`,
})
class HostComponent {
  readonly on = signal(false);
  readonly disabled = signal(false);
}

describe('PcSwitchComponent', () => {
  function mount() {
    const fixture = TestBed.createComponent(HostComponent);
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    return { fixture, el, button: el.querySelector('button')! };
  }

  it('is a switch named by its visible label and described by its line', () => {
    const { el, button } = mount();
    expect(button.getAttribute('role')).toBe('switch');
    expect(button.getAttribute('aria-checked')).toBe('false');
    expect(el.querySelector('#' + button.getAttribute('aria-labelledby'))!.textContent).toBe('Cook from my pantry');
    expect(el.querySelector('#' + button.getAttribute('aria-describedby'))!.textContent).toBe(
      'Rank by what you already have',
    );
  });

  it('flips on a press of the switch or of its label, and draws a tick when on', () => {
    const { fixture, el, button } = mount();
    button.click();
    fixture.detectChanges();
    expect(fixture.componentInstance.on()).toBeTrue();
    expect(button.getAttribute('aria-checked')).toBe('true');
    expect(el.querySelector('.thumb')!.textContent!.trim()).toBe('✓');

    (el.querySelector('label') as HTMLLabelElement).click();
    fixture.detectChanges();
    expect(fixture.componentInstance.on()).toBeFalse();
    expect(el.querySelector('.thumb')!.textContent!.trim()).toBe('');
  });

  it('does nothing while disabled', () => {
    const { fixture, button } = mount();
    fixture.componentInstance.disabled.set(true);
    fixture.detectChanges();
    expect(button.disabled).toBeTrue();
    button.click();
    fixture.detectChanges();
    expect(fixture.componentInstance.on()).toBeFalse();
  });

  it('gives the switch a 44px target', () => {
    const { fixture, button } = mount();
    document.body.appendChild(fixture.nativeElement);
    expect(button.getBoundingClientRect().height).toBeGreaterThanOrEqual(44);
    (fixture.nativeElement as HTMLElement).remove();
  });
});
