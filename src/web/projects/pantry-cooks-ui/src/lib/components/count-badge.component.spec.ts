import { TestBed } from '@angular/core/testing';

import { PcCountBadgeComponent } from './count-badge.component';

describe('PcCountBadgeComponent', () => {
  function mount(count: number): HTMLElement {
    const fixture = TestBed.createComponent(PcCountBadgeComponent);
    fixture.componentRef.setInput('count', count);
    fixture.detectChanges();
    return fixture.nativeElement as HTMLElement;
  }

  it('is read with its button, never on its own', () => {
    expect(mount(5).getAttribute('aria-hidden')).toBe('true');
  });

  it('prints the count, caps it, and draws nothing at zero', () => {
    expect(mount(5).textContent!.trim()).toBe('5');
    expect(mount(140).textContent!.trim()).toBe('99+');
    const empty = mount(0);
    expect(empty.textContent!.trim()).toBe('');
    expect(empty.hasAttribute('data-empty')).toBeTrue();
  });

  it('is drawn in the commerce accent', () => {
    const el = mount(3);
    document.body.appendChild(el);
    const probe = document.createElement('span');
    probe.style.backgroundColor = 'var(--pc-orange)';
    document.body.appendChild(probe);
    expect(getComputedStyle(el).backgroundColor).toBe(getComputedStyle(probe).backgroundColor);
    el.remove();
    probe.remove();
  });
});
