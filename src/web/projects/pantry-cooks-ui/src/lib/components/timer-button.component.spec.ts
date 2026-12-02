import { TestBed } from '@angular/core/testing';

import { PcTimerAction, PcTimerButtonComponent, PcTimerState } from './timer-button.component';

describe('PcTimerButtonComponent', () => {
  function mount(state: PcTimerState, remaining = '') {
    const fixture = TestBed.createComponent(PcTimerButtonComponent);
    fixture.componentRef.setInput('minutes', 15);
    fixture.componentRef.setInput('state', state);
    fixture.componentRef.setInput('remaining', remaining);
    fixture.componentRef.setInput('step', 'step 1');
    fixture.detectChanges();
    const actions: PcTimerAction[] = [];
    fixture.componentInstance.action.subscribe((a) => actions.push(a));
    const el = fixture.nativeElement as HTMLElement;
    return { el, button: el.querySelector('button')!, actions };
  }

  it('says what a press will do in every state, and emits that action', () => {
    const cases: [PcTimerState, string, PcTimerAction][] = [
      ['idle', 'Start 15-min timer', 'start'],
      ['running', 'Pause · 12:34 left', 'pause'],
      ['paused', 'Resume · 12:34 left', 'resume'],
      ['done', "Time's up · Reset", 'reset'],
    ];
    for (const [state, words, action] of cases) {
      const { el, button, actions } = mount(state, '12:34');
      expect(el.querySelector('.words')!.textContent).toBe(words);
      expect(button.getAttribute('aria-label')).toBe(`${words}, step 1`);
      expect(el.getAttribute('data-state')).toBe(state);
      button.click();
      expect(actions).toEqual([action]);
    }
  });

  it('announces done once, and says nothing while it runs', () => {
    expect(mount('running', '12:34').el.querySelector('[role="alert"]')!.textContent).toBe('');
    expect(mount('done').el.querySelector('[role="alert"]')!.textContent).toBe('Timer done for step 1.');
  });

  it('is a 44px button', () => {
    const { el, button } = mount('idle');
    document.body.appendChild(el);
    expect(button.getBoundingClientRect().height).toBeGreaterThanOrEqual(44);
    el.remove();
  });
});
