import { ChangeDetectionStrategy, Component } from '@angular/core';
import { PcPageHeadComponent } from '@pantry-cooks/ui';

/**
 * Where the signed-in app starts. Its pages — pantry, lists, plans, recipe box, settings — arrive with their
 * own prompts; this is what `PantryCooks.Web` serves under `/app/` until then, so the bundle, the host and the
 * gateway route can be verified end to end.
 */
@Component({
  selector: 'pc-start',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [PcPageHeadComponent],
  templateUrl: './start.component.html',
  styleUrl: './start.component.scss',
})
export class StartComponent {}
