import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';

import { PcFilterGroupComponent } from './filter-group.component';
import { PcFilterPanelComponent } from './filter-panel.component';

@Component({
  standalone: true,
  imports: [PcFilterPanelComponent, PcFilterGroupComponent],
  template: `
    <div [style.width]="width()">
      <pc-filter-panel [activeLabel]="active()">
        @if (active()) {
          <button pcFilterPanelActions type="button">Clear all</button>
        }
        <pc-filter-group legend="Ingredients"><input aria-label="Ingredient" /></pc-filter-group>
        <pc-filter-group legend="Total time"><button type="button">Under 30 min</button></pc-filter-group>
        <ul pcFilterPanelResults>
          <li>A result</li>
        </ul>
      </pc-filter-panel>
    </div>
  `,
})
class HostComponent {
  readonly width = signal('1200px');
  readonly active = signal('');
}

describe('PcFilterPanelComponent', () => {
  async function create(width: string, active = '') {
    await TestBed.configureTestingModule({ imports: [HostComponent] }).compileComponents();
    const fixture = TestBed.createComponent(HostComponent);
    fixture.componentInstance.width.set(width);
    fixture.componentInstance.active.set(active);
    fixture.detectChanges();
    await fixture.whenStable();
    // The observer reports the first size after a frame.
    await new Promise((resolve) => requestAnimationFrame(() => setTimeout(resolve)));
    fixture.detectChanges();
    return { fixture, el: fixture.nativeElement as HTMLElement };
  }

  it('is a region named by its heading, holding a fieldset for each filter and the results beside it', async () => {
    const { el } = await create('1200px');

    const aside = el.querySelector('aside')!;
    const heading = el.querySelector(`#${aside.getAttribute('aria-labelledby')}`)!;
    expect(heading.tagName).toBe('H2');
    expect(heading.textContent?.trim()).toBe('Filters');
    expect([...el.querySelectorAll('fieldset > legend')].map((legend) => legend.textContent?.trim())).toEqual([
      'Ingredients',
      'Total time',
    ]);
    expect(el.querySelector('.results ul[pcFilterPanelResults]')).not.toBeNull();
  });

  it('stands beside the results, open, where it is wide', async () => {
    const { el } = await create('1200px');

    const details = el.querySelector('details')!;
    expect(details.open).toBeTrue();
    expect(el.querySelector('pc-filter-panel')?.getAttribute('data-wide')).toBe('true');
    const panel = el.querySelector('aside')!.getBoundingClientRect();
    const results = el.querySelector('.results')!.getBoundingClientRect();
    expect(results.left).toBeGreaterThan(panel.right - 1);
    expect(getComputedStyle(el.querySelector('.heading')!).display).not.toBe('none');
  });

  it('folds above the results where it is narrow, saying what is on, and the cook opens it', async () => {
    const { el } = await create('360px', '2 on');

    const details = el.querySelector('details')!;
    expect(details.open).toBeFalse();
    const summary = el.querySelector('summary')!;
    expect(summary.textContent?.replace(/\s+/g, ' ').trim()).toBe('Filters, 2 on');
    expect(summary.getBoundingClientRect().height).toBeGreaterThanOrEqual(44);
    const panel = el.querySelector('aside')!.getBoundingClientRect();
    const results = el.querySelector('.results')!.getBoundingClientRect();
    expect(results.top).toBeGreaterThan(panel.bottom - 1);

    summary.click();
    await new Promise((resolve) => setTimeout(resolve));
    expect(details.open).toBeTrue();
    expect(el.querySelector('[pcFilterPanelActions]')?.textContent).toContain('Clear all');
  });

  it('keeps the column open where it is wide, even when its summary is toggled', async () => {
    const { el } = await create('1200px');

    const details = el.querySelector('details')!;
    details.open = false;
    await new Promise((resolve) => setTimeout(resolve));
    expect(details.open).toBeTrue();
  });
});

describe('PcFilterGroupComponent', () => {
  it('names its controls by its legend, ruling off a group after another', async () => {
    await TestBed.configureTestingModule({ imports: [HostComponent] }).compileComponents();
    const fixture = TestBed.createComponent(HostComponent);
    fixture.detectChanges();

    const groups = [...(fixture.nativeElement as HTMLElement).querySelectorAll('pc-filter-group')];
    expect(groups[0].querySelector('fieldset input')).not.toBeNull();
    expect(getComputedStyle(groups[0]).borderTopStyle).toBe('none');
    expect(getComputedStyle(groups[1]).borderTopStyle).toBe('solid');
  });
});
