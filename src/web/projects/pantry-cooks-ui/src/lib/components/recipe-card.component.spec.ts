import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';

import { PcMatchBarComponent } from './match-bar.component';
import { PcRecipeCardComponent } from './recipe-card.component';

@Component({
  imports: [PcRecipeCardComponent, PcMatchBarComponent],
  template: `<pc-recipe-card
    title="Weeknight Chicken Tikka Masala"
    [tested]="tested()"
    [rating]="rating()"
    ratingCount="1.2k"
    time="45 min"
    level="Easy"
    [saved]="saved()"
    (saveToggled)="toggles = toggles + 1"
  >
    <a pcRecipeCardTitle href="/recipes/weeknight-chicken-tikka-masala">Weeknight Chicken Tikka Masala</a>
    <pc-match-bar [have]="9" [need]="12" [toBuy]="3" />
    <button pcRecipeCardActions type="button">Add to plan</button>
  </pc-recipe-card>`,
})
class HostComponent {
  readonly tested = signal(true);
  readonly saved = signal<boolean | null>(false);
  readonly rating = signal(4.8);
  toggles = 0;
}

describe('PcRecipeCardComponent', () => {
  function mount() {
    const fixture = TestBed.createComponent(HostComponent);
    fixture.detectChanges();
    return { fixture, el: fixture.nativeElement as HTMLElement };
  }

  it("heads the card with the consumer's own link", () => {
    const { el } = mount();
    const link = el.querySelector('h3 a')!;
    expect(link.textContent).toBe('Weeknight Chicken Tikka Masala');
    expect(link.getAttribute('href')).toBe('/recipes/weeknight-chicken-tikka-masala');
  });

  it('shows the Tested badge only for a tested recipe', () => {
    const { fixture, el } = mount();
    expect(el.querySelector('pc-badge')!.textContent!.trim()).toBe('Tested');
    fixture.componentInstance.tested.set(false);
    fixture.detectChanges();
    expect(el.querySelector('pc-badge')).toBeNull();
  });

  it('prints the rating rounded as the stars say it, so the screen and a screen reader agree', () => {
    const { fixture, el } = mount();
    fixture.componentInstance.rating.set(4.75);
    fixture.detectChanges();

    expect(el.querySelector('.rating strong')!.textContent).toBe('4.8');
    expect(el.querySelector('[role="img"]')!.getAttribute('aria-label')).toBe('4.8 out of 5');

    fixture.componentInstance.rating.set(5);
    fixture.detectChanges();
    expect(el.querySelector('.rating strong')!.textContent).toBe('5');
  });

  it('reads out the rating and prints the facts and the match', () => {
    const { el } = mount();
    expect(el.querySelector('[role="img"]')!.getAttribute('aria-label')).toBe('4.8 out of 5');
    expect(el.querySelector('.facts')!.textContent).toContain('(1.2k)');
    expect(el.querySelector('.facts')!.textContent).toContain('45 min');
    expect(el.querySelector('.facts')!.textContent).toContain('Easy');
    expect(el.querySelector('pc-match-bar')).not.toBeNull();
  });

  it('saves with a toggle named by the recipe, and hides it when the state is not known', () => {
    const { fixture, el } = mount();
    const save = el.querySelector<HTMLButtonElement>('button.save')!;
    // The name is the button's own text, so it always contains the visible word (WCAG 2.2, 2.5.3).
    const name = () => save.textContent!.replace(/\s+/g, ' ').trim();
    const visible = () => save.querySelector('.pc-sr-only')!.previousSibling!.textContent!.trim();
    expect(save.hasAttribute('aria-label')).toBeFalse();
    expect(save.getAttribute('aria-pressed')).toBe('false');
    expect(name()).toBe('Save Weeknight Chicken Tikka Masala');
    save.click();
    expect(fixture.componentInstance.toggles).toBe(1);

    fixture.componentInstance.saved.set(true);
    fixture.detectChanges();
    expect(save.getAttribute('aria-pressed')).toBe('true');
    expect(name()).toBe('Save Weeknight Chicken Tikka Masala');
    expect(name()).toContain(visible());
    // Pressed is not colour alone: the glyph changes too.
    expect(save.querySelector('pc-icon')!.getAttribute('data-name')).toBe('check');

    fixture.componentInstance.saved.set(null);
    fixture.detectChanges();
    expect(el.querySelector('button.save')).toBeNull();
  });

  it('places the projected actions last', () => {
    const { el } = mount();
    expect(el.querySelector('.actions')!.textContent).toContain('Add to plan');
  });
});
