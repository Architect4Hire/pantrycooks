import { ChangeDetectionStrategy, Component, computed, input, output } from '@angular/core';

import { PcIconComponent } from './icon.component';

/** Where a step's timer is. The consumer's timer service owns it; this only draws it. */
export type PcTimerState = 'idle' | 'running' | 'paused' | 'done';

/** What a press asks the consumer's timer service to do, decided by the state the button was in. */
export type PcTimerAction = 'start' | 'pause' | 'resume' | 'reset';

const ACTION_FOR: Readonly<Record<PcTimerState, PcTimerAction>> = {
  idle: 'start',
  running: 'pause',
  paused: 'resume',
  done: 'reset',
};

/**
 * A method step's timer: "Start 15-min timer", then the time left, then "Time's up".
 *
 * **The timer is the consumer's.** A timer has to outlive a scroll, a screen lock and a step change, so it lives in
 * the feature's timer service; this button draws its `state` and the `remaining` text the service formats
 * ("12:34"), and emits one `action` per press — `start`, `pause`, `resume` or `reset`, decided by the state it was
 * pressed in. It starts no interval of its own.
 *
 * **Said once, not every second.** The running time is visible but not live, or a screen reader would read every
 * tick; the button's name carries the time left when it is focused. Reaching `done` is announced once, assertively,
 * because a cook may not be looking.
 *
 * Tomato, cook mode's colour, in every state, with the state also in the words and the glyph. 44px tall.
 */
@Component({
  selector: 'pc-timer-button',
  standalone: true,
  imports: [PcIconComponent],
  host: { '[attr.data-state]': 'state()' },
  templateUrl: './timer-button.component.html',
  styleUrl: './timer-button.component.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PcTimerButtonComponent {
  /** The step's timer length in whole minutes, for the idle words: "Start 15-min timer". */
  readonly minutes = input(0);
  /**
   * The length in the consumer's own words — "1 min 30 sec" — for a timer that is not a whole number of minutes; when
   * given it is the idle words' length ("Start 1 min 30 sec timer") in place of `minutes`.
   */
  readonly duration = input('');
  readonly state = input<PcTimerState>('idle');
  /** The time left as the timer service formats it ("12:34"); shown while running or paused. */
  readonly remaining = input('');
  /** Names the step in the words a screen reader hears ("step 2"), so several timers on one page are told apart. */
  readonly step = input('');
  /**
   * Whether reaching done is announced from this button. A page that draws one timer in two places, or announces the
   * end itself (a toast), turns it off on its buttons so the end is said once.
   */
  readonly announce = input(true);

  readonly action = output<PcTimerAction>();

  protected readonly words = computed(() => {
    switch (this.state()) {
      case 'running':
        return `Pause · ${this.remaining()} left`;
      case 'paused':
        return `Resume · ${this.remaining()} left`;
      case 'done':
        return "Time's up · Reset";
      default:
        return this.duration() ? `Start ${this.duration()} timer` : `Start ${this.minutes()}-min timer`;
    }
  });

  protected readonly name = computed(() => (this.step() ? `${this.words()}, ${this.step()}` : this.words()));

  protected readonly announcement = computed(() =>
    this.announce() && this.state() === 'done' ? `Timer done${this.step() ? ` for ${this.step()}` : ''}.` : '',
  );

  protected press(): void {
    this.action.emit(ACTION_FOR[this.state()]);
  }
}
