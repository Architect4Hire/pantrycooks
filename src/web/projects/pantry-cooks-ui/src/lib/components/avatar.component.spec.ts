import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';

import { PcAvatarComponent } from './avatar.component';

@Component({
  imports: [PcAvatarComponent],
  template: `<pc-avatar name="Dana Kim"><img pcAvatarPicture alt="" width="48" height="48" /></pc-avatar>`,
})
class PictureHostComponent {}

describe('PcAvatarComponent', () => {
  function mount(name: string, decorative = false, initials = ''): HTMLElement {
    const fixture = TestBed.createComponent(PcAvatarComponent);
    fixture.componentRef.setInput('name', name);
    fixture.componentRef.setInput('decorative', decorative);
    fixture.componentRef.setInput('initials', initials);
    fixture.detectChanges();
    return fixture.nativeElement as HTMLElement;
  }

  it('draws initials from the first two words of the name', () => {
    expect(mount('Dana Kim').textContent!.trim()).toBe('DK');
    expect(mount('maya patel singh').textContent!.trim()).toBe('MP');
    expect(mount('Sam').textContent!.trim()).toBe('S');
    expect(mount('Sam', false, 'jr').textContent!.trim()).toBe('JR');
  });

  it('is an image named by the person, or hidden when the name is already beside it', () => {
    const named = mount('Dana Kim');
    expect(named.getAttribute('role')).toBe('img');
    expect(named.getAttribute('aria-label')).toBe('Dana Kim');
    const decorative = mount('Dana Kim', true);
    expect(decorative.getAttribute('aria-hidden')).toBe('true');
    expect(decorative.hasAttribute('role')).toBeFalse();
  });

  it("shows the consumer's own picture over the initials", () => {
    const fixture = TestBed.createComponent(PictureHostComponent);
    fixture.detectChanges();
    document.body.appendChild(fixture.nativeElement);
    const img = (fixture.nativeElement as HTMLElement).querySelector('img')!;
    expect(getComputedStyle(img).position).toBe('absolute');
    (fixture.nativeElement as HTMLElement).remove();
  });
});
