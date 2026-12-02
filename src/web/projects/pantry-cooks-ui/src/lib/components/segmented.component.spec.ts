import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';

import { PcSegmentedComponent } from './segmented.component';

@Component({
  imports: [PcSegmentedComponent],
  template: `<pc-segmented label="Units" [options]="options" [(value)]="units" />`,
})
class HostComponent {
  readonly options = [
    { value: 'us', label: 'US' },
    { value: 'metric', label: 'Metric' },
  ];
  readonly units = signal('us');
}

describe('PcSegmentedComponent', () => {
  function mount() {
    const fixture = TestBed.createComponent(HostComponent);
    fixture.detectChanges();
    document.body.appendChild(fixture.nativeElement);
    const el = fixture.nativeElement as HTMLElement;
    return { fixture, el, buttons: [...el.querySelectorAll('button')] };
  }

  afterEach(() => document.querySelectorAll('ng-component, [ng-version]').forEach((n) => n.remove()));

  it('says in development when it is given other than two to four answers', () => {
    const error = spyOn(console, 'error');
    const { fixture } = mount();
    expect(error).not.toHaveBeenCalled();

    const lone = TestBed.createComponent(PcSegmentedComponent);
    lone.componentRef.setInput('label', 'Units');
    lone.componentRef.setInput('options', [{ value: 'us', label: 'US' }]);
    lone.detectChanges();
    expect(error).toHaveBeenCalledWith(jasmine.stringContaining('takes two to four'));
    fixture.destroy();
  });

  it('is a named group of pressed buttons, not a tablist', () => {
    const { el, buttons } = mount();
    expect(el.querySelector('[role="group"]')!.getAttribute('aria-label')).toBe('Units');
    expect(el.querySelector('[role="tablist"]')).toBeNull();
    expect(buttons.map((b) => b.getAttribute('aria-pressed'))).toEqual(['true', 'false']);
  });

  it('chooses on a press', () => {
    const { fixture, buttons } = mount();
    buttons[1].click();
    fixture.detectChanges();
    expect(fixture.componentInstance.units()).toBe('metric');
    expect(buttons[1].getAttribute('aria-pressed')).toBe('true');
  });

  it('moves and chooses with the arrow keys, wrapping at the ends', () => {
    const { fixture, buttons } = mount();
    buttons[0].focus();
    buttons[0].dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowRight', bubbles: true }));
    fixture.detectChanges();
    expect(fixture.componentInstance.units()).toBe('metric');
    expect(document.activeElement).toBe(buttons[1]);

    buttons[1].dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowRight', bubbles: true }));
    fixture.detectChanges();
    expect(fixture.componentInstance.units()).toBe('us');
    expect(document.activeElement).toBe(buttons[0]);
  });

  it('keeps every answer in the tab order and 44px tall with its edge', () => {
    const { el, buttons } = mount();
    expect(buttons.every((b) => b.tabIndex === 0)).toBeTrue();
    expect(el.querySelector('.segmented')!.getBoundingClientRect().height).toBeGreaterThanOrEqual(44);
  });
});
