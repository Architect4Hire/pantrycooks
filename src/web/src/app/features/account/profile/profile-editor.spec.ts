import { provideZonelessChangeDetection } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';

import { NO_ANSWER } from '../../../models/account.models';
import { MyProfile } from '../../../models/profile.models';
import { MediaApiService } from '../../../services/media-api.service';
import { ProfilesApiService } from '../../../services/profiles-api.service';
import { ProfileEditorComponent } from './profile-editor.component';

function mine(over: Partial<MyProfile> = {}): MyProfile {
  return {
    handle: null,
    displayName: null,
    bio: null,
    picture: null,
    contentState: null,
    reason: null,
    publishedDisplayName: null,
    publishedAt: null,
    updatedAt: null,
    handleEditable: true,
    ...over,
  };
}

const text = (el: Element | null) => el?.textContent?.replace(/\s+/g, ' ').trim() ?? '';

describe('The account’s own public profile (RP.3.9)', () => {
  let api: jasmine.SpyObj<ProfilesApiService>;
  let media: jasmine.SpyObj<MediaApiService>;
  let harness: RouterTestingHarness;

  beforeEach(() => {
    api = jasmine.createSpyObj<ProfilesApiService>('ProfilesApiService', ['getMyProfile', 'writeMyProfile']);
    media = jasmine.createSpyObj<MediaApiService>('MediaApiService', ['uploadProfilePhoto', 'get']);
  });

  afterEach(() => harness?.fixture.destroy());

  async function open(): Promise<HTMLElement> {
    TestBed.configureTestingModule({
      providers: [
        provideZonelessChangeDetection(),
        provideRouter([{ path: 'account/profile', component: ProfileEditorComponent }]),
        { provide: ProfilesApiService, useValue: api },
        { provide: MediaApiService, useValue: media },
      ],
    });

    harness = await RouterTestingHarness.create();
    await harness.navigateByUrl('/account/profile');
    await settle();
    return harness.routeNativeElement!;
  }

  async function settle(): Promise<void> {
    for (let round = 0; round < 8; round++) {
      await harness.fixture.whenStable();
      await Promise.resolve();
      harness.fixture.detectChanges();
    }
  }

  function field(el: HTMLElement, id: string): HTMLInputElement | HTMLTextAreaElement | null {
    return el.querySelector(`#${id}`);
  }

  function type(el: HTMLElement, id: string, value: string): void {
    const input = field(el, id)!;
    input.value = value;
    input.dispatchEvent(new Event('input'));
  }

  it('offers the handle while it may still be chosen, and writes what was typed', async () => {
    api.getMyProfile.and.resolveTo({ ok: true, value: mine() });
    api.writeMyProfile.and.resolveTo({
      ok: true,
      value: mine({ handle: 'sam-cooks', displayName: 'Sam', contentState: 'pending', handleEditable: false }),
    });

    const el = await open();

    expect(field(el, 'your-profile-handle')).not.toBeNull();

    type(el, 'your-profile-handle', 'sam-cooks');
    type(el, 'your-profile-name', 'Sam');
    type(el, 'your-profile-bio', 'Weeknight cook.');

    el.querySelector<HTMLButtonElement>('button[type="submit"]')!.click();
    await settle();

    expect(api.writeMyProfile).toHaveBeenCalledWith({
      handle: 'sam-cooks',
      displayName: 'Sam',
      bio: 'Weeknight cook.',
      pictureAssetId: null,
    });

    // The server's own state, said rather than guessed.
    expect(text(el)).toContain('With the moderators');
    expect(text(el)).toContain('Saved.');
  });

  it('stops offering the handle once the server says it is fixed, and sends none', async () => {
    api.getMyProfile.and.resolveTo({
      ok: true,
      value: mine({
        handle: 'sam-cooks',
        displayName: 'Sam',
        contentState: 'published',
        publishedDisplayName: 'Sam',
        publishedAt: '2026-03-02T12:00:00Z',
        handleEditable: false,
      }),
    });
    api.writeMyProfile.and.resolveTo({ ok: true, value: mine({ handle: 'sam-cooks', handleEditable: false }) });

    const el = await open();

    expect(field(el, 'your-profile-handle')).toBeNull();
    expect(text(el)).toContain('@sam-cooks');

    // Its owner reads what a stranger reads, from the page where they wrote it.
    expect(el.querySelector('a[href="/profiles/sam-cooks"]')).not.toBeNull();

    el.querySelector<HTMLButtonElement>('button[type="submit"]')!.click();
    await settle();

    expect(api.writeMyProfile).toHaveBeenCalledWith(jasmine.objectContaining({ handle: null, displayName: 'Sam' }));
  });

  it('writes nothing until the server has said what the account already has', async () => {
    api.getMyProfile.and.resolveTo({ ok: false, problem: NO_ANSWER });

    const el = await open();

    // The `PUT` replaces the whole profile, so a save made now would wipe a sentence and a picture its owner had
    // already written (RP.3.8's lesson). There is no form and no Save: there is a way to try again.
    expect(el.querySelector('button[type="submit"]')).toBeNull();
    expect(text(el)).toContain('could not be loaded');
    expect(text(el)).toContain('Try again');
    expect(api.writeMyProfile).not.toHaveBeenCalled();
  });

  it('shows the moderator’s own words where a reading was refused', async () => {
    api.getMyProfile.and.resolveTo({
      ok: true,
      value: mine({
        handle: 'sam-cooks',
        displayName: 'Sam',
        contentState: 'rejected',
        reason: 'That name impersonates us.',
        handleEditable: false,
      }),
    });

    const el = await open();

    expect(text(el)).toContain('Not published');
    expect(text(el)).toContain('That name impersonates us.');
  });

  it('says a refused field beside the field it is about', async () => {
    api.getMyProfile.and.resolveTo({ ok: true, value: mine() });
    api.writeMyProfile.and.resolveTo({
      ok: false,
      problem: {
        status: 409,
        code: 'community.profile.handle_taken.conflict',
        title: 'Another cook has that handle.',
        fieldErrors: { handle: ['Another cook has that handle.'] },
        retry: 'same',
      },
    });

    const el = await open();

    type(el, 'your-profile-handle', 'sam-cooks');
    type(el, 'your-profile-name', 'Sam');
    el.querySelector<HTMLButtonElement>('button[type="submit"]')!.click();
    await settle();

    const handleField = el.querySelector('pc-field');
    expect(text(handleField)).toContain('Another cook has that handle.');
  });

  it('sends the name the server holds when the cook removes their picture, not what they are typing', async () => {
    const held = mine({
      handle: 'sam-cooks',
      displayName: 'Sam',
      bio: 'Weeknight cook.',
      handleEditable: false,
      contentState: 'published',
      picture: {
        assetId: 'a1',
        width: 1200,
        height: 1200,
        altText: null,
        rightsHolder: null,
        attribution: null,
        sources: [],
      },
    });

    api.getMyProfile.and.resolveTo({ ok: true, value: held });
    api.writeMyProfile.and.resolveTo({ ok: true, value: mine({ ...held, picture: null }) });

    const el = await open();

    // The cook starts rewriting their bio and then takes their picture off, without saving.
    type(el, 'your-profile-bio', 'Half a new sentence');

    Array.from(el.querySelectorAll('button'))
      .find((button) => text(button).includes('Remove your picture'))!
      .click();
    await settle();

    // A write the cook did not ask for carries the words the server holds: half a sentence is not something they
    // asked a moderator to read (RP.3.8's lesson).
    expect(api.writeMyProfile).toHaveBeenCalledWith({
      handle: null,
      displayName: 'Sam',
      bio: 'Weeknight cook.',
      pictureAssetId: null,
    });
  });

  it('keeps what the cook has typed since a write they did not make', async () => {
    const held = mine({ handle: 'sam-cooks', displayName: 'Sam', handleEditable: false });
    api.getMyProfile.and.resolveTo({ ok: true, value: held });

    let answer: (value: { ok: true; value: MyProfile }) => void = () => undefined;
    api.writeMyProfile.and.returnValue(
      new Promise((resolve) => {
        answer = resolve;
      }),
    );

    const el = await open();

    el.querySelector<HTMLButtonElement>('button[type="submit"]')!.click();
    await harness.fixture.whenStable();

    // The cook carries on typing while the save is in flight.
    type(el, 'your-profile-name', 'Samantha');

    answer({ ok: true, value: held });
    await settle();

    // Their own words stand: an answer to the write they made a moment ago does not undo them.
    expect(field(el, 'your-profile-name')!.value).toBe('Samantha');
  });

  it('names a picture on the profile only once Media says it is ready', async () => {
    api.getMyProfile.and.resolveTo({
      ok: true,
      value: mine({ handle: 'sam-cooks', displayName: 'Sam', handleEditable: false }),
    });
    api.writeMyProfile.and.resolveTo({
      ok: true,
      value: mine({ handle: 'sam-cooks', displayName: 'Sam', handleEditable: false }),
    });
    media.uploadProfilePhoto.and.resolveTo({
      ok: true,
      value: {
        id: 'asset-1',
        purpose: 'profile-photo',
        status: 'scanned',
        altText: null,
        width: 1200,
        height: 1200,
        rejectionReason: null,
      },
    });

    const el = await open();

    const input = el.querySelector<HTMLInputElement>('pc-uploader input[type="file"]');
    expect(input).not.toBeNull();

    // The upload itself names nothing: the page waits for the pipeline, so it never sends a picture the server
    // would refuse.
    expect(api.writeMyProfile).not.toHaveBeenCalled();
  });
});
