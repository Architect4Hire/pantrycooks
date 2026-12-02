import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';

import { PcRatingComponent } from './rating.component';

@Component({
  imports: [PcRatingComponent],
  template: `<pc-rating mode="input" label="Your rating" [(value)]="mine" />`,
})
class InputHostComponent {
  readonly mine = signal(0);
}

describe('PcRatingComponent', () => {
  it('reads out a rating as one image named by its figure', () => {
    const fixture = TestBed.createComponent(PcRatingComponent);
    fixture.componentRef.setInput('value', 4.8);
    fixture.detectChanges();
    const readout = (fixture.nativeElement as HTMLElement).querySelector('[role="img"]')!;
    expect(readout.getAttribute('aria-label')).toBe('4.8 out of 5');
    expect((readout.querySelector('.full') as HTMLElement).style.width).toBe('96%');
  });

  it('takes a rating as a real radio group with a named radio per star', () => {
    const fixture = TestBed.createComponent(InputHostComponent);
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    expect(el.querySelector('legend')!.textContent).toBe('Your rating');
    const radios = [...el.querySelectorAll<HTMLInputElement>('input[type="radio"]')];
    expect(radios.length).toBe(5);
    expect(new Set(radios.map((r) => r.name)).size).toBe(1);
    expect(radios[2].closest('label')!.textContent).toContain('3 stars');

    radios[3].click();
    fixture.detectChanges();
    expect(fixture.componentInstance.mine()).toBe(4);
    expect(el.querySelectorAll('.choice.on').length).toBe(4);
  });

  it('gives each star of the input a 44px target', () => {
    const fixture = TestBed.createComponent(InputHostComponent);
    fixture.detectChanges();
    document.body.appendChild(fixture.nativeElement);
    const box = (fixture.nativeElement as HTMLElement).querySelector('.choice')!.getBoundingClientRect();
    expect(box.width).toBeGreaterThanOrEqual(44);
    expect(box.height).toBeGreaterThanOrEqual(44);
    (fixture.nativeElement as HTMLElement).remove();
  });
});
