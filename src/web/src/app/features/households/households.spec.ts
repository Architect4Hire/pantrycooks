import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';

import { NO_ANSWER, Outcome, Problem } from '../../models/account.models';
import {
  Household,
  HouseholdMember,
  InvitationPreview,
  decodeHousehold,
  decodeHouseholds,
  decodeInvitationMade,
  decodeInvitationPreview,
} from '../../models/household.models';
import { HouseholdsApiService } from '../../services/households-api.service';
import { SessionService, SessionState } from '../../services/session.service';
import { HeldInvitation } from './held-invitation';
import { HouseholdComponent } from './household.component';
import { HouseholdsComponent } from './households.component';
import { JoinHouseholdComponent } from './join-household.component';

const ROBERT: HouseholdMember = { id: 'm1', name: 'Robert', role: 'owner', isYou: true };
const SAM: HouseholdMember = { id: 'm2', name: 'Sam', role: 'member', isYou: false };

function household(over: Partial<Household> = {}): Household {
  return {
    slug: 'bcdfghjkmnpq',
    name: 'The Felkins',
    kind: 'shared',
    role: 'owner',
    version: 1,
    maxMembers: 12,
    members: [ROBERT, SAM],
    invitations: [],
    ...over,
  };
}

/** The same household as Sam sees it. */
const AS_SAM = household({
  role: 'member',
  members: [
    { ...ROBERT, isYou: false },
    { ...SAM, isYou: true },
  ],
});

const refused = (over: Partial<Problem>): Outcome<never> => ({ ok: false, problem: { ...NO_ANSWER, ...over } });
const ok = <T>(value: T): Promise<Outcome<T>> => Promise.resolve({ ok: true, value });

let api: jasmine.SpyObj<HouseholdsApiService>;
let session: ReturnType<typeof signal<SessionState>>;
let harness: RouterTestingHarness;

async function open(url: string): Promise<void> {
  harness = await RouterTestingHarness.create(url);
  await settle();
}

async function settle(): Promise<void> {
  await harness.fixture.whenStable();
  harness.detectChanges();
  await harness.fixture.whenStable();
}

const page = (): HTMLElement => harness.routeNativeElement!.parentElement!;
const said = (): string => (page().textContent ?? '').replace(/\s+/g, ' ');

/** A button or link by its words, on the page or in the drawer the page moved to the body. */
function control(words: string): HTMLElement {
  const found = [...document.querySelectorAll<HTMLElement>('button, a')].find(
    (item) => (item.textContent ?? '').replace(/\s+/g, ' ').trim() === words,
  );
  if (!found) throw new Error(`Nothing on the page says "${words}".`);
  return found;
}

const offers = (words: string): boolean => {
  try {
    return control(words) !== null;
  } catch {
    return false;
  }
};

async function press(words: string): Promise<void> {
  control(words).click();
  await settle();
}

async function type(selector: string, value: string): Promise<void> {
  const field = document.querySelector<HTMLInputElement>(selector)!;
  field.value = value;
  field.dispatchEvent(new Event('input'));
  await settle();
}

describe('households (AC-02, RP.5.1)', () => {
  beforeEach(() => {
    api = jasmine.createSpyObj<HouseholdsApiService>('HouseholdsApiService', [
      'list',
      'create',
      'get',
      'rename',
      'renameYourself',
      'removeMember',
      'makeOwner',
      'leave',
      'invite',
      'cancelInvitation',
      'preview',
      'accept',
    ]);
    session = signal<SessionState>({ status: 'signed-in', displayName: 'Robert Felkins' });
    TestBed.configureTestingModule({
      providers: [
        { provide: HouseholdsApiService, useValue: api },
        { provide: SessionService, useValue: { session, ensureChecked: () => Promise.resolve() } },
        provideRouter([
          { path: 'households', component: HouseholdsComponent },
          { path: 'households/join', component: JoinHouseholdComponent },
          { path: 'households/:slug', component: HouseholdComponent },
        ]),
      ],
    });
  });

  describe('household models', () => {
    it('decode what the server answers', () => {
      expect(
        decodeHouseholds({
          households: [{ slug: 's', name: 'My kitchen', kind: 'personal', role: 'owner', memberCount: 1 }],
          mayAddMore: true,
        })?.households[0].kind,
      ).toBe('personal');
      expect(decodeHousehold(household())).toEqual(household());
      expect(
        decodeInvitationMade({
          invitation: { id: 'i', email: null, createdAt: 'x', expiresAt: '2026-12-28T12:00:00Z' },
          emailed: false,
          link: 'https://x/#token=t',
        })?.link,
      ).toBe('https://x/#token=t');
      expect(
        decodeInvitationPreview({ householdName: 'H', invitedBy: null, expiresAt: 'x', joinedSlug: null })
          ?.householdName,
      ).toBe('H');
    });

    it('refuse what is not one', () => {
      expect(decodeHouseholds({ households: [{ slug: 's' }], mayAddMore: true })).toBeNull();
      expect(decodeHousehold({ ...household(), role: 'admin' })).toBeNull();
      expect(decodeHousehold({ ...household(), members: [{ ...SAM, isYou: 'yes' }] })).toBeNull();
      expect(decodeInvitationMade({ emailed: true, link: null })).toBeNull();
      expect(decodeInvitationPreview(null)).toBeNull();
    });
  });

  describe('HouseholdsComponent', () => {
    const mine = [
      { slug: 'p', name: 'My kitchen', kind: 'personal', role: 'owner', memberCount: 1 },
      { slug: 's', name: 'The Felkins', kind: 'shared', role: 'member', memberCount: 3 },
    ] as const;

    it('lists each household with who is in it and what you are there', async () => {
      api.list.and.returnValue(ok({ households: mine, mayAddMore: true }));
      await open('/households');

      const cards = [...page().querySelectorAll('article')].map((card) =>
        (card.textContent ?? '').replace(/\s+/g, ' '),
      );
      expect(cards[0]).toContain('My kitchen');
      expect(cards[0]).toContain('Just you');
      expect(cards[0]).toContain('Personal');
      expect(cards[1]).toContain('3 people');
      expect(cards[1]).toContain('Member');
      expect(control('The Felkins').getAttribute('href')).toBe('/households/s');
    });

    it('offers no new household when the server says there is no room for one', async () => {
      api.list.and.returnValue(ok({ households: mine, mayAddMore: false }));
      await open('/households');

      expect(offers('Create a household')).toBeFalse();
    });

    it('makes one under the name the account already has, and opens it', async () => {
      api.list.and.returnValue(ok({ households: mine, mayAddMore: true }));
      api.create.and.returnValue(ok(household()));
      api.get.and.returnValue(ok(household()));
      await open('/households');

      await press('Create a household');
      expect(document.querySelector<HTMLInputElement>('#household-your-name')!.value).toBe('Robert Felkins');
      await type('#household-name', ' The Felkins ');
      await press('Create the household');

      expect(api.create).toHaveBeenCalledOnceWith('The Felkins', 'Robert Felkins');
      expect(TestBed.inject(Router).url).toBe('/households/bcdfghjkmnpq');
    });

    it('says a refused name beside its field and keeps what was typed', async () => {
      api.list.and.returnValue(ok({ households: mine, mayAddMore: true }));
      api.create.and.resolveTo(
        refused({ status: 400, fieldErrors: { name: ['Leave web addresses out of the name.'] }, retry: 'none' }),
      );
      await open('/households');

      await press('Create a household');
      await type('#household-name', 'prizes.example');
      await press('Create the household');

      expect(document.querySelector('[role="dialog"]')!.textContent).toContain('Leave web addresses out of the name.');
      expect(document.querySelector<HTMLInputElement>('#household-name')!.value).toBe('prizes.example');
    });

    it('offers a retry when it cannot be read', async () => {
      api.list.and.resolveTo({ ok: false, problem: NO_ANSWER });
      await open('/households');
      expect(said()).toContain('could not be reached');

      api.list.and.returnValue(ok({ households: mine, mayAddMore: true }));
      await press('Try again');
      expect(said()).toContain('My kitchen');
    });
  });

  describe('HouseholdComponent', () => {
    const at = '/households/bcdfghjkmnpq';

    it('offers the owner everything and a member only their own name and the way out', async () => {
      api.get.and.returnValue(ok(household()));
      await open(at);
      expect(offers('Remove Sam')).toBeTrue();
      expect(offers('Make owner (Sam)')).toBeTrue();
      expect(offers('Rename')).toBeTrue();
      expect(offers('Send an invitation')).toBeTrue();
      expect(offers('Leave')).toBeFalse();
      expect(said()).toContain('Make somebody else the owner first');
    });

    it('shows a member no way to change anybody else', async () => {
      api.get.and.returnValue(ok(AS_SAM));
      await open(at);

      for (const owners of ['Remove Robert', 'Make owner (Robert)', 'Rename', 'Send an invitation']) {
        expect(offers(owners)).withContext(owners).toBeFalse();
      }
      expect(offers('Change your name')).toBeTrue();
      expect(offers('Leave')).toBeTrue();
    });

    it('shows a personal household as one nobody joins or leaves', async () => {
      api.get.and.returnValue(ok(household({ kind: 'personal', members: [{ ...ROBERT, name: null }], maxMembers: 1 })));
      await open(at);

      expect(said()).toContain('yours alone');
      expect(offers('Send an invitation')).toBeFalse();
      expect(offers('Leave')).toBeFalse();
      expect(offers('Rename')).toBeTrue();
    });

    it('asks before it removes somebody, and does nothing when told to keep them', async () => {
      api.get.and.returnValue(ok(household()));
      api.removeMember.and.returnValue(ok(household({ members: [ROBERT] })));
      await open(at);

      await press('Remove Sam');
      expect(api.removeMember).not.toHaveBeenCalled();
      expect(said()).toContain('Sam will no longer see anything');
      await press('Keep Sam');
      expect(said()).not.toContain('Sam will no longer see anything');

      await press('Remove Sam');
      // The row's own button and the question's say the same; the question's is the last.
      [...page().querySelectorAll<HTMLButtonElement>('button')]
        .filter((item) => (item.textContent ?? '').replace(/\s+/g, ' ').trim() === 'Remove Sam')
        .at(-1)!
        .click();
      await settle();

      expect(api.removeMember).toHaveBeenCalledOnceWith('bcdfghjkmnpq', 'm2');
      expect(said()).toContain('Sam is out of the household.');
      // The button that was pressed is gone, so focus goes to the list it was in.
      expect(document.activeElement?.textContent).toContain('People');
    });

    it('hands over, and then offers what a member is offered', async () => {
      api.get.and.returnValue(ok(household()));
      api.makeOwner.and.returnValue(
        ok(
          household({
            role: 'member',
            members: [
              { ...SAM, role: 'owner' },
              { ...ROBERT, role: 'member' },
            ],
          }),
        ),
      );
      await open(at);

      await press('Make owner (Sam)');
      await press('Make Sam the owner');

      expect(api.makeOwner).toHaveBeenCalledOnceWith('bcdfghjkmnpq', 'm2');
      expect(said()).toContain('Sam is the owner now.');
      expect(offers('Send an invitation')).toBeFalse();
      expect(offers('Leave')).toBeTrue();
    });

    it('emails an invitation and lists it, and never shows its link', async () => {
      api.get.and.returnValue(ok(household()));
      api.invite.and.returnValue(
        ok({
          invitation: { id: 'i1', email: 'sam@example.com', expiresAt: '2026-12-28T12:00:00Z' },
          emailed: true,
          link: null,
        }),
      );
      await open(at);

      await type('#invite-email', ' sam@example.com ');
      await press('Send an invitation');

      expect(api.invite).toHaveBeenCalledOnceWith('bcdfghjkmnpq', 'sam@example.com');
      expect(said()).toContain('We sent an invitation to sam@example.com.');
      expect(document.querySelector('#invite-link')).toBeNull();
      expect(offers('Cancel the invitation: sam@example.com')).toBeTrue();
      expect(document.querySelector<HTMLInputElement>('#invite-email')!.value).toBe('');
    });

    it('asks for an address before it sends anything', async () => {
      api.get.and.returnValue(ok(household()));
      await open(at);

      await press('Send an invitation');

      expect(api.invite).not.toHaveBeenCalled();
      expect(said()).toContain('Enter the email address to send it to.');
    });

    it('gives the link when it was asked for, and when the email could not be sent', async () => {
      api.get.and.returnValue(ok(household()));
      const made = (id: string) =>
        ok({
          invitation: { id, email: null, expiresAt: '2026-12-28T12:00:00Z' },
          emailed: false,
          link: 'https://pantrycooks.test/app/households/join#token=t',
        });
      api.invite.and.returnValues(made('i1'), made('i2'));
      await open(at);

      await press('Make a link instead');
      expect(api.invite).toHaveBeenCalledOnceWith('bcdfghjkmnpq', null);
      expect(document.querySelector<HTMLInputElement>('#invite-link')!.value).toContain('#token=t');

      await type('#invite-email', 'sam@example.com');
      await press('Send an invitation');
      expect(said()).toContain('We could not send the email.');
      expect(document.querySelector('#invite-link')).not.toBeNull();
    });

    it('cancels a waiting invitation and takes its link off the page', async () => {
      api.get.and.returnValue(
        ok(household({ invitations: [{ id: 'i1', email: 'sam@example.com', expiresAt: '2026-12-28T12:00:00Z' }] })),
      );
      api.cancelInvitation.and.returnValue(ok(true as const));
      await open(at);

      await press('Cancel the invitation: sam@example.com');

      expect(api.cancelInvitation).toHaveBeenCalledOnceWith('bcdfghjkmnpq', 'i1');
      expect(said()).not.toContain('sam@example.com');
      expect(said()).toContain('Its link no longer works.');
    });

    it('asks before leaving, says what closes, and says goodbye on the library', async () => {
      api.get.and.returnValue(ok(household({ members: [ROBERT] })));
      api.leave.and.returnValue(ok(true as const));
      api.list.and.returnValue(ok({ households: [], mayAddMore: true }));
      await open(at);
      expect(said()).toContain('leaving closes the household');

      await press('Leave');
      expect(api.leave).not.toHaveBeenCalled();
      await press('Leave and close it');

      expect(TestBed.inject(Router).url).toBe('/households');
      expect(said()).toContain('You have left The Felkins.');
    });

    it('renames from the version it read, and after a stale answer from the new one', async () => {
      api.get.and.returnValues(ok(household()), ok(household({ version: 2, name: 'Elm Street' })));
      api.rename.and.returnValues(
        Promise.resolve(refused({ status: 409, title: 'This household was renamed.', retry: 'reread' })),
        ok(household({ version: 3, name: 'Oak Street' })),
      );
      await open(at);

      await press('Rename');
      await type('#household-new-name', 'Oak Street');
      await press('Save the name');
      expect(document.querySelector('[role="dialog"]')!.textContent).toContain('This household was renamed.');
      expect(document.querySelector<HTMLInputElement>('#household-new-name')!.value).toBe('Oak Street');

      await press('Save the name');
      expect(api.rename.calls.allArgs()).toEqual([
        ['bcdfghjkmnpq', 1, 'Oak Street'],
        ['bcdfghjkmnpq', 2, 'Oak Street'],
      ]);
      expect(said()).toContain('Oak Street');
    });

    it('says a household that is not yours is not there, with no retry', async () => {
      api.get.and.resolveTo(
        refused({ status: 404, title: 'There is no such household, or you are not in it.', retry: 'none' }),
      );
      await open(at);

      expect(said()).toContain('There is no such household');
      expect(offers('Try again')).toBeFalse();
    });
  });

  describe('JoinHouseholdComponent', () => {
    const link = '/households/join#token=tok-en_1';
    const invitation: InvitationPreview = {
      householdName: 'The Felkins',
      invitedBy: 'Robert',
      expiresAt: '2026-12-28T12:00:00Z',
      joinedSlug: null,
    };

    it('takes the token out of the address bar before anything else', async () => {
      api.preview.and.returnValue(ok(invitation));
      await open(link);

      expect(TestBed.inject(Router).url).toBe('/households/join');
      expect(api.preview).toHaveBeenCalledOnceWith('tok-en_1');
    });

    it('says whose household it is, joins under the name given, and opens it', async () => {
      api.preview.and.returnValue(ok(invitation));
      api.accept.and.returnValue(ok(AS_SAM));
      api.get.and.returnValue(ok(AS_SAM));
      await open(link);
      expect(said()).toContain('Join The Felkins?');
      expect(said()).toContain('Robert invited you.');
      expect(api.accept).not.toHaveBeenCalled();

      await type('#join-name', ' Sam ');
      await press('Join the household');

      expect(api.accept).toHaveBeenCalledOnceWith('tok-en_1', 'Sam');
      expect(TestBed.inject(Router).url).toBe('/households/bcdfghjkmnpq');
      expect(TestBed.inject(HeldInvitation).get()).toBeNull();
    });

    it('offers sign-in without the token in any address, and still has it on the way back', async () => {
      session.set({ status: 'signed-out' });
      await open(link);

      expect(api.preview).not.toHaveBeenCalled();
      const signIn = control('Sign in').getAttribute('href')!;
      expect(decodeURIComponent(signIn)).toBe('/account/sign-in?returnUrl=/households/join');

      session.set({ status: 'signed-in', displayName: 'Sam' });
      api.preview.and.returnValue(ok(invitation));
      api.list.and.returnValue(ok({ households: [], mayAddMore: true }));
      await harness.navigateByUrl('/households');
      await harness.navigateByUrl('/households/join');
      await settle();
      expect(api.preview).toHaveBeenCalledOnceWith('tok-en_1');
    });

    it('tells somebody already in it so, and uses nothing up', async () => {
      api.preview.and.returnValue(ok({ ...invitation, joinedSlug: 'bcdfghjkmnpq' }));
      await open(link);

      expect(said()).toContain('You are already in The Felkins');
      expect(control('Open the household').getAttribute('href')).toBe('/households/bcdfghjkmnpq');
      expect(offers('Join the household')).toBeFalse();
    });

    it('says an invitation is dead, and drops one that dies while it is being read', async () => {
      api.preview.and.returnValue(ok(invitation));
      api.accept.and.resolveTo(refused({ status: 404, title: 'This invitation has been used.', retry: 'none' }));
      await open(link);

      await press('Join the household');

      expect(said()).toContain('This invitation has been used.');
      expect(offers('Join the household')).toBeFalse();
      expect(offers('Try again')).toBeFalse();
      expect(TestBed.inject(HeldInvitation).get()).toBeNull();
    });

    it('keeps the form for a name the server refused', async () => {
      api.preview.and.returnValue(ok(invitation));
      api.accept.and.resolveTo(
        refused({ status: 400, fieldErrors: { yourName: ['Enter the name the others will see.'] }, retry: 'none' }),
      );
      await open(link);

      await type('#join-name', '');
      await press('Join the household');

      expect(said()).toContain('Enter the name the others will see.');
      expect(TestBed.inject(HeldInvitation).get()).toBe('tok-en_1');
    });

    it('asks for the whole link when there is no token', async () => {
      await open('/households/join');

      expect(said()).toContain('Open the link again');
      expect(api.preview).not.toHaveBeenCalled();
    });
  });
});
