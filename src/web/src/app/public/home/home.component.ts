import { ChangeDetectionStrategy, Component } from '@angular/core';
import { PcButtonComponent, PcPageHeadComponent, PcSearchFieldComponent, PcToolbarComponent } from '@pantry-cooks/ui';

/**
 * The public home page's shell. The home feed (BR-01), editorial rows and seasonal hubs arrive with their own
 * prompts; this is what the SSR host renders until then, so the host, the gateway route and the server HTML can
 * be verified end to end.
 */
@Component({
  selector: 'pc-home',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [PcButtonComponent, PcPageHeadComponent, PcSearchFieldComponent, PcToolbarComponent],
  templateUrl: './home.component.html',
  styleUrl: './home.component.scss',
})
export class HomeComponent {}
