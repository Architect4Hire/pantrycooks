import { DOCUMENT, DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, signal, viewChild } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import {
  PcAvatarComponent,
  PcBackLinkComponent,
  PcBadgeComponent,
  PcButtonComponent,
  PcDrawerComponent,
  PcFieldComponent,
  PcNoticeComponent,
  PcPageHeadComponent,
  PcSkeletonComponent,
  PcTopicCardComponent,
} from '@pantry-cooks/ui';

import { Outcome, Problem } from '../../models/account.models';
import { HOUSEHOLD_LIMITS, Household, HouseholdInvitation, HouseholdMember } from '../../models/household.models';
import { HouseholdsApiService } from '../../services/households-api.service';
import { ROLE_WORDS, fieldProblem, wholeProblem } from './household-words';

/** What is being asked about before it is done. One question at a time. */
type Asking =
  { readonly about: 'remove' | 'make-owner'; readonly member: HouseholdMember } | { readonly about: 'leave' };

/**
 * One household (AC-02, RP.5.1), a **detail** page: its people, the invitations still waiting, and the way out. The
 * owner invites, removes, renames and hands over; a member reads, changes their own name and leaves. Which of those is
 * offered follows the role the server answered, and the server decides again on every request.
 *
 * A change that takes somebody out, hands the household over or leaves it asks first, in place, where the person can
 * still see who they are asking about.
 */
@Component({
  selector: 'pc-household',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    DatePipe,
    FormsModule,
    RouterLink,
    PcAvatarComponent,
    PcBackLinkComponent,
    PcBadgeComponent,
    PcButtonComponent,
    PcDrawerComponent,
    PcFieldComponent,
    PcNoticeComponent,
    PcPageHeadComponent,
    PcSkeletonComponent,
    PcTopicCardComponent,
  ],
  templateUrl: './household.component.html',
  styleUrl: './household.component.scss',
})
export class HouseholdComponent {
  private readonly api = inject(HouseholdsApiService);
  private readonly router = inject(Router);
  private readonly document = inject(DOCUMENT);
  private readonly slug = inject(ActivatedRoute).snapshot.paramMap.get('slug') ?? '';

  protected readonly limits = HOUSEHOLD_LIMITS;
  protected readonly roleWords = ROLE_WORDS;

  protected readonly household = signal<Household | null>(null);
  protected readonly loading = signal(true);
  /** Why there is no household to show. */
  protected readonly problem = signal<Problem | null>(null);

  /** What was just done, and what was just refused, each said in one place. */
  protected readonly notice = signal('');
  protected readonly refused = signal('');
  protected readonly asking = signal<Asking | null>(null);
  protected readonly busy = signal(false);

  protected readonly owner = computed(() => this.household()?.role === 'owner');
  protected readonly shared = computed(() => this.household()?.kind === 'shared');
  protected readonly alone = computed(() => this.household()?.members.length === 1);
  protected readonly full = computed(() => {
    const household = this.household();
    return household !== null && household.members.length >= household.maxMembers;
  });

  // ---- Inviting ---------------------------------------------------------------------------------------------------

  protected readonly email = signal('');
  protected readonly inviting = signal<'email' | 'link' | null>(null);
  protected readonly inviteProblem = signal<Problem | null>(null);
  /** What an invitation came to, said in the card it is about: on a phone the top of the page is out of sight. */
  protected readonly inviteNotice = signal('');
  /** The link just made, until another is made or the page is left. It is never told again. */
  protected readonly link = signal<string | null>(null);
  protected readonly copied = signal('');

  // ---- Names, in a drawer -----------------------------------------------------------------------------------------

  protected readonly renaming = signal<'household' | 'yourself' | null>(null);
  protected readonly newName = signal('');
  protected readonly renameProblem = signal<Problem | null>(null);

  private readonly people = viewChild<PcTopicCardComponent>('people');
  private readonly invitations = viewChild<PcTopicCardComponent>('invitations');

  constructor() {
    void this.load();
  }

  protected async load(): Promise<void> {
    this.loading.set(true);
    this.problem.set(null);
    const answer = await this.api.get(this.slug);
    this.loading.set(false);
    if (answer.ok) this.household.set(answer.value);
    else this.problem.set(answer.problem);
  }

  protected nameOf(member: HouseholdMember): string {
    return member.name ?? 'You';
  }

  // ---- People -----------------------------------------------------------------------------------------------------

  protected isAsking(about: 'remove' | 'make-owner', member: HouseholdMember): boolean {
    const asking = this.asking();
    return asking !== null && asking.about === about && 'member' in asking && asking.member.id === member.id;
  }

  protected ask(asking: Asking): void {
    this.clearWords();
    this.asking.set(asking);
  }

  protected async remove(member: HouseholdMember): Promise<void> {
    if (
      await this.change(
        () => this.api.removeMember(this.slug, member.id),
        `${this.nameOf(member)} is out of the household.`,
      )
    )
      this.people()?.focusHeading();
  }

  protected async makeOwner(member: HouseholdMember): Promise<void> {
    if (await this.change(() => this.api.makeOwner(this.slug, member.id), `${this.nameOf(member)} is the owner now.`)) {
      this.link.set(null);
      this.people()?.focusHeading();
    }
  }

  protected async leave(): Promise<void> {
    if (this.busy()) return;
    this.busy.set(true);
    const answer = await this.api.leave(this.slug);
    this.busy.set(false);
    if (!answer.ok) {
      this.asking.set(null);
      this.refused.set(answer.problem.title);
      return;
    }
    await this.router.navigate(['/households'], { state: { left: this.household()?.name } });
  }

  // ---- Inviting ---------------------------------------------------------------------------------------------------

  protected inviteError(): string {
    return fieldProblem(this.inviteProblem(), 'email');
  }

  protected inviteRefusal(): string {
    return wholeProblem(this.inviteProblem());
  }

  protected async invite(by: 'email' | 'link'): Promise<void> {
    if (this.inviting()) return;
    this.clearWords();
    const email = this.email().trim();
    if (by === 'email' && email === '') {
      this.inviteProblem.set({
        status: 400,
        code: 'household.invalid',
        title: 'Check the highlighted fields.',
        fieldErrors: { email: ['Enter the email address to send it to.'] },
        retry: 'none',
      });
      return;
    }

    this.inviting.set(by);
    const answer = await this.api.invite(this.slug, by === 'email' ? email : null);
    this.inviting.set(null);
    if (!answer.ok) {
      this.inviteProblem.set(answer.problem);
      return;
    }

    const { invitation, emailed, link } = answer.value;
    this.household.update((household) =>
      household ? { ...household, invitations: [invitation, ...household.invitations] } : household,
    );
    this.link.set(link);
    if (by === 'email') this.email.set('');
    this.inviteNotice.set(
      emailed
        ? `We sent an invitation to ${email}.`
        : by === 'email'
          ? 'We could not send the email. The invitation is made: pass the link on yourself.'
          : 'The link is ready to pass on.',
    );
  }

  protected async copy(link: string, field: HTMLInputElement): Promise<void> {
    try {
      await this.document.defaultView!.navigator.clipboard.writeText(link);
      this.copied.set('Copied.');
    } catch {
      field.select();
      this.copied.set('Your browser did not let us copy it. The link is selected: copy it yourself.');
    }
  }

  protected async cancel(invitation: HouseholdInvitation): Promise<void> {
    if (this.busy()) return;
    this.clearWords();
    this.busy.set(true);
    const answer = await this.api.cancelInvitation(this.slug, invitation.id);
    this.busy.set(false);

    // Gone already is what was asked for: somebody used it, or it ran out. The page reads itself again to say which.
    if (!answer.ok) {
      this.inviteProblem.set(answer.problem);
      if (answer.problem.status === 404) await this.load();
      return;
    }

    this.link.set(null);
    this.household.update((household) =>
      household
        ? { ...household, invitations: household.invitations.filter((waiting) => waiting.id !== invitation.id) }
        : household,
    );
    this.inviteNotice.set('The invitation is cancelled. Its link no longer works.');
    this.invitations()?.focusHeading();
  }

  // ---- Names ------------------------------------------------------------------------------------------------------

  protected startRenaming(what: 'household' | 'yourself'): void {
    const household = this.household();
    if (!household) return;
    this.clearWords();
    this.renameProblem.set(null);
    this.newName.set(
      what === 'household' ? household.name : (household.members.find((member) => member.isYou)?.name ?? ''),
    );
    this.renaming.set(what);
  }

  protected renameError(): string {
    return fieldProblem(this.renameProblem(), 'name');
  }

  protected renameRefusal(): string {
    return wholeProblem(this.renameProblem());
  }

  protected async rename(): Promise<void> {
    const what = this.renaming();
    const household = this.household();
    if (!what || !household || this.busy()) return;

    this.busy.set(true);
    this.renameProblem.set(null);
    const name = this.newName().trim();
    const answer =
      what === 'household'
        ? await this.api.rename(this.slug, household.version, name)
        : await this.api.renameYourself(this.slug, name);
    this.busy.set(false);

    if (!answer.ok) {
      this.renameProblem.set(answer.problem);
      // The words typed stay in the drawer, over the version to try again from.
      if (answer.problem.retry === 'reread') await this.reread();
      return;
    }

    this.household.set(answer.value);
    this.renaming.set(null);
    this.notice.set(what === 'household' ? 'The household has its new name.' : 'The others see your new name.');
  }

  // -----------------------------------------------------------------------------------------------------------------

  /** One change the household itself answers. True when it was made. */
  private async change(write: () => Promise<Outcome<Household>>, done: string): Promise<boolean> {
    if (this.busy()) return false;
    this.busy.set(true);
    const answer = await write();
    this.busy.set(false);
    this.asking.set(null);

    if (!answer.ok) {
      this.refused.set(answer.problem.title);
      if (answer.problem.status === 404 || answer.problem.status === 403) await this.load();
      return false;
    }

    this.household.set(answer.value);
    this.notice.set(done);
    return true;
  }

  /** The household as it stands, without the page going back to its skeleton. */
  private async reread(): Promise<void> {
    const answer = await this.api.get(this.slug);
    if (answer.ok) this.household.set(answer.value);
  }

  private clearWords(): void {
    this.notice.set('');
    this.refused.set('');
    this.copied.set('');
    this.inviteProblem.set(null);
    this.inviteNotice.set('');
    this.asking.set(null);
  }
}
