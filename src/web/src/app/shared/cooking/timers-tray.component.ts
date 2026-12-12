import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { PcTimerAction, PcTimerButtonComponent, PcToastRegionComponent } from '@pantry-cooks/ui';

import { CookingPlatform } from '../../core/cooking/cooking-platform';
import { StepTimer, StepTimers } from '../../core/cooking/step-timers';
import { timerLength } from '../../public/recipe/recipe-words';

/**
 * Every step timer of the recipe on screen, in one place (RP.2.4, CK-04): on the recipe page above its method, and in
 * cook mode under its bar, so several timers can run at once and each stays in reach whichever step is on screen. A
 * timer belongs to its recipe and is discarded on leaving it (PC-245), so every timer here is this recipe's.
 *
 * It also holds the toasts that say a timer has ended — present even when no timer runs, so the live region exists
 * before it has anything to say — and, once the page has loaded, what this browser cannot do for a timer
 * ({@link CookingPlatform}). Nothing of it is on paper.
 */
@Component({
  selector: 'pc-timers-tray',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [PcTimerButtonComponent, PcToastRegionComponent],
  templateUrl: './timers-tray.component.html',
  styleUrl: './timers-tray.component.scss',
})
export class TimersTrayComponent {
  protected readonly timers = inject(StepTimers);
  private readonly platform = inject(CookingPlatform);

  protected readonly platformWords = computed(() => this.platform.timerWords());
  protected readonly timerLength = timerLength;

  protected stepWords(timer: StepTimer): string {
    return `step ${timer.stepNumber}`;
  }

  protected act(timer: StepTimer, action: PcTimerAction): void {
    this.timers.act(timer, action);
  }
}
