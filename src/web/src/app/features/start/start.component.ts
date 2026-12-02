import { ChangeDetectionStrategy, Component, OnInit, inject } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { PcButtonComponent, PcNoticeComponent, PcPageHeadComponent, PcSkeletonComponent } from '@pantry-cooks/ui';

import { SessionService } from '../../services/session.service';

/**
 * Where the signed-in app starts. Its pages — pantry, lists, plans, recipe box, settings — arrive with their own
 * prompts; until the shell does, this says who is signed in and offers what the account can do now (RP.0.5).
 */
@Component({
  selector: 'pc-start',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, PcButtonComponent, PcNoticeComponent, PcPageHeadComponent, PcSkeletonComponent],
  templateUrl: './start.component.html',
  styleUrl: './start.component.scss',
})
export class StartComponent implements OnInit {
  private readonly sessions = inject(SessionService);
  private readonly router = inject(Router);

  protected readonly session = this.sessions.session;

  ngOnInit(): void {
    void this.sessions.ensureChecked();
  }

  protected retry(): void {
    void this.sessions.refresh();
  }

  protected async signOut(): Promise<void> {
    await this.sessions.signOut();
    await this.router.navigate(['/account/sign-in']);
  }
}
