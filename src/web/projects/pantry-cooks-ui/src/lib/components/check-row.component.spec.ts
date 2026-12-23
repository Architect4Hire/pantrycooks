import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';

import { PcCheckRowComponent } from './check-row.component';
import { PcPantryStatusComponent } from './pantry-status.component';

@Component({
  imports: [PcCheckRowComponent, PcPantryStatusComponent],
  template: `<pc-check-row label="fresh ginger, grated" quantity="1 tbsp" [(checked)]="done">
    <pc-pantry-status pcCheckRowStatus status="missing" />
  </pc-check-row>`,
})
class HostComponent {
  readonly done = signal(false);
}

describe('PcCheckRowComponent', () => {
  function mount() {
    const fixture = TestBed.createComponent(HostComponent);
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    return { fixture, el, input: el.querySelector('input')! };
  }

  it('is a real checkbox labelled by the quantity and the words', () => {
    const { el, input } = mount();
    expect(input.type).toBe('checkbox');
    const label = el.querySelector(`label[for="${input.id}"]`)!;
    expect(label.textContent!.replace(/\s+/g, ' ').trim()).toBe('1 tbsp fresh ginger, grated');
  });

  it('keeps the status outside the label, so it is not read as the item', () => {
    const { el } = mount();
    expect(el.querySelector('label pc-pantry-status')).toBeNull();
    expect(el.querySelector('.status pc-pantry-status')).not.toBeNull();
  });

  it('ticks, strikes the line through and keeps it announced as checked', () => {
    const { fixture, el, input } = mount();
    document.body.appendChild(el);
    input.click();
    fixture.detectChanges();
    expect(fixture.componentInstance.done()).toBeTrue();
    expect(input.checked).toBeTrue();
    expect(el.querySelector('pc-check-row')!.hasAttribute('data-checked')).toBeTrue();
    expect(getComputedStyle(el.querySelector('.text')!).textDecorationLine).toBe('line-through');
    expect(el.querySelector('.tick')!.textContent).toBe('✓');
    el.remove();
  });

  it('toggles from the keyboard with Space, which is the browser checkbox’s own', () => {
    const { fixture, input } = mount();
    input.focus();
    expect(document.activeElement).toBe(input);
    input.click(); // what Space does to a focused checkbox
    fixture.detectChanges();
    expect(fixture.componentInstance.done()).toBeTrue();
  });

  it('is a 44px line', () => {
    const { el } = mount();
    document.body.appendChild(el);
    expect(el.querySelector('label')!.getBoundingClientRect().height).toBeGreaterThanOrEqual(44);
    el.remove();
  });

  it('gives a long status a line of its own in a narrow column, and never squeezes the words', () => {
    const fixture = TestBed.createComponent(LongStatusHost);
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    document.body.appendChild(el);

    const words = el.querySelector<HTMLElement>('.text')!.getBoundingClientRect();
    const status = el.querySelector<HTMLElement>('.status')!.getBoundingClientRect();
    expect(words.width).toBeGreaterThan(150);
    expect(words.height).toBeLessThan(80);
    expect(status.top).toBeGreaterThanOrEqual(words.bottom - 1);
    expect(el.querySelector<HTMLElement>('pc-check-row')!.getBoundingClientRect().right).toBeLessThanOrEqual(241);
    el.remove();
  });

  it('keeps a trailing status at the row’s end on a line of its own, and a note where it starts', () => {
    const fixture = TestBed.createComponent(TrailingStatusHost);
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    document.body.appendChild(el);

    const [trailing, note] = [...el.querySelectorAll<HTMLElement>('pc-check-row')];
    const end = (row: HTMLElement) =>
      row.getBoundingClientRect().right - row.querySelector('.status')!.getBoundingClientRect().right;
    const start = (row: HTMLElement) =>
      row.querySelector('.status')!.getBoundingClientRect().left - row.getBoundingClientRect().left;
    expect(trailing.hasAttribute('data-trailing')).toBeTrue();
    expect(end(trailing)).toBeLessThan(1);
    expect(start(note)).toBeLessThan(1);
    el.remove();
  });
});

@Component({
  imports: [PcCheckRowComponent],
  template: `<div style="width: 240px">
    <pc-check-row label="1 cup plus 2 tbsp all-purpose flour, sifted twice" [trailing]="true">
      <button pcCheckRowStatus type="button">Remove</button>
    </pc-check-row>
    <pc-check-row label="1 cup plus 2 tbsp all-purpose flour, sifted twice">
      <span pcCheckRowStatus>(not scaled)</span>
    </pc-check-row>
  </div>`,
})
class TrailingStatusHost {}

@Component({
  imports: [PcCheckRowComponent],
  template: `<div style="width: 240px">
    <pc-check-row label="1 cup plus 2 tbsp all-purpose flour">
      <span pcCheckRowStatus>(not scaled: adjust it for 8 servings)</span>
    </pc-check-row>
  </div>`,
})
class LongStatusHost {}
