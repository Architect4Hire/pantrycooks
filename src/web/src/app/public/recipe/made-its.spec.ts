import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';

import { NO_ANSWER } from '../../models/account.models';
import { MadeItPicture, MyMadeIt, RecipeMadeIts } from '../../models/made-it.models';
import { MadeItsApiService } from '../../services/made-its-api.service';
import { MediaApiService } from '../../services/media-api.service';
import { SessionService, SessionState } from '../../services/session.service';
import { MadeItPanelComponent } from './made-it-panel.component';
import { RecipeMadeItsComponent } from './recipe-made-its.component';

function picture(assetId = 'a1'): MadeItPicture {
  return {
    assetId,
    width: 1600,
    height: 1200,
    altText: 'A bowl of soup with bread beside it',
    rightsHolder: null,
    attribution: null,
    sources: [
      {
        format: 'jpeg',
        mediaType: 'image/jpeg',
        srcset: '/api/v1/media/renditions/abc 640w',
        renditions: [{ id: 'abc', url: '/api/v1/media/renditions/abc', width: 640, height: 480, byteSize: 90000 }],
      },
    ],
  };
}

function madeIts(over: Partial<RecipeMadeIts> = {}): RecipeMadeIts {
  return {
    recipeId: 'r1',
    figures: { madeItCount: 12, galleryCount: 2 },
    madeIts: [
      // One cook has a public profile and one has not (CM-08, RP.3.9).
      {
        id: 'm1',
        madeOn: '2026-12-02',
        note: 'Doubled the garlic.',
        publishedAt: '2026-12-02T12:00:00Z',
        photos: [picture()],
        author: { handle: 'sam-cooks', displayName: 'Sam' },
      },
      {
        id: 'm2',
        madeOn: '2026-12-01',
        note: null,
        publishedAt: '2026-12-01T12:00:00Z',
        photos: [picture('a2')],
        author: null,
      },
    ],
    nextCursor: null,
    ...over,
  };
}

function mine(over: Partial<MyMadeIt> = {}): MyMadeIt {
  return {
    recipeId: 'r1',
    id: null,
    madeOn: null,
    note: null,
    publishedNote: null,
    photos: [],
    contentState: 'none',
    reason: null,
    updatedAt: null,
    timesMade: 0,
    figures: { madeItCount: 12, galleryCount: 2 },
    ...over,
  };
}

const text = (el: Element | null) => el?.textContent?.replace(/\s+/g, ' ').trim() ?? '';

describe('The recipe page’s "I made it" check-ins (RP.3.8)', () => {
  let api: jasmine.SpyObj<MadeItsApiService>;
  let media: jasmine.SpyObj<MediaApiService>;
  let harness: RouterTestingHarness;

  beforeEach(() => {
    api = jasmine.createSpyObj<MadeItsApiService>('MadeItsApiService', ['getMadeIts', 'getMyMadeIt', 'writeMyMadeIt']);
    media = jasmine.createSpyObj<MediaApiService>('MediaApiService', ['uploadRecipePhoto', 'uploadReviewPhoto', 'get']);
  });

  afterEach(() => harness?.fixture.destroy());

  async function settle(): Promise<void> {
    for (let round = 0; round < 8; round++) {
      await harness.fixture.whenStable();
      await Promise.resolve();
      harness.fixture.detectChanges();
    }
  }

  describe('what other cooks made', () => {
    @Component({
      imports: [RecipeMadeItsComponent],
      template: '<pc-recipe-made-its recipeId="r1" [read]="read()" />',
    })
    class Host {
      readonly read = signal<RecipeMadeIts | null>(madeIts());
    }

    async function open(read: RecipeMadeIts | null = madeIts()): Promise<HTMLElement> {
      TestBed.configureTestingModule({
        providers: [
          provideRouter([{ path: 'recipes/soup', component: Host }]),
          { provide: MadeItsApiService, useValue: api },
        ],
      });

      harness = await RouterTestingHarness.create();
      await harness.navigateByUrl('/recipes/soup');
      harness.routeDebugElement!.componentInstance.read.set(read);
      harness.fixture.detectChanges();
      return harness.routeNativeElement!;
    }

    it('draws the server’s count and the passed cards', async () => {
      const el = await open();

      // The figure is the server's, read as a sentence; the page works nothing out.
      expect(text(el)).toContain('12 cooks have made this');
      expect(text(el)).toContain('Doubled the garlic.');
      expect(el.querySelectorAll('.made-its > li').length).toBe(2);
    });

    it('names a cook with a public profile and links to it, and nobody else', async () => {
      const el = await open();

      // One of the two cooks published a profile; the other's card is its day, its note and its photographs
      // (CM-08, RP.3.9).
      const bylines = Array.from(el.querySelectorAll('.by'));
      expect(bylines.length).toBe(1);
      expect(text(bylines[0])).toContain('Sam');
      expect(bylines[0].querySelector('a')?.getAttribute('href')).toBe('/profiles/sam-cooks');
    });

    it('says why the count is larger than the gallery', async () => {
      const el = await open();

      // A check-in counts at once and what it shows waits for a person, so the two figures differ by design — and
      // the card says so rather than reading as a gallery that lost cards.
      expect(text(el)).toContain('without a photograph or a note, or are waiting');
    });

    it('draws each photograph as a picture with its intrinsic size and the uploader’s words', async () => {
      const el = await open();
      const img = el.querySelector<HTMLImageElement>('img')!;

      expect(img.getAttribute('width')).toBe('1600');
      expect(img.getAttribute('height')).toBe('1200');
      expect(img.getAttribute('alt')).toBe('A bowl of soup with bread beside it');
      expect(img.getAttribute('src')).toBe('/api/v1/media/renditions/abc');
    });

    it('says nobody has made it rather than drawing an empty gallery', async () => {
      const el = await open(madeIts({ figures: { madeItCount: 0, galleryCount: 0 }, madeIts: [] }));

      expect(text(el)).toContain('Nobody has said they made this yet');
      expect(el.querySelectorAll('.made-its > li').length).toBe(0);
    });

    it('says the check-ins could not be loaded, and the rest of the page is still a page', async () => {
      const el = await open(null);

      expect(text(el)).toContain('couldn’t load what other cooks made');
      expect(el.querySelectorAll('.made-its > li').length).toBe(0);
    });

    it('reads the next page in the browser when a cook asks for more', async () => {
      api.getMadeIts.and.resolveTo({
        ok: true,
        value: madeIts({
          madeIts: [
            {
              id: 'm3',
              madeOn: '2026-11-30',
              note: 'A bit salty.',
              publishedAt: '2026-11-30T12:00:00Z',
              photos: [],
              author: null,
            },
          ],
          nextCursor: null,
        }),
      });

      const el = await open(madeIts({ nextCursor: 'cursor-1' }));
      const more = Array.from(el.querySelectorAll<HTMLButtonElement>('button[pcButton]')).at(-1)!;

      expect(text(more)).toBe('Show more');
      more.click();
      await settle();

      expect(api.getMadeIts).toHaveBeenCalledOnceWith('r1', 'cursor-1');
      expect(text(el)).toContain('A bit salty.');
      expect(el.querySelectorAll('.made-its > li').length).toBe(3);
    });

    it('names each "View larger" button by the photograph it opens', async () => {
      const el = await open();

      // Six buttons reading the same thing out of context is a name that says nothing (WCAG 2.4.6).
      const named = Array.from(el.querySelectorAll<HTMLButtonElement>('button[pcButton]'))
        .map((button) => text(button))
        .filter((label) => label.startsWith('View larger'));

      expect(named[0]).toContain('photograph 1 of 1');
      expect(named[0]).toContain('December 2, 2026');
    });

    it('writes a day as the day it was, whatever zone the reader is in', async () => {
      const el = await open(madeIts({ madeIts: [{ ...madeIts().madeIts[0], madeOn: '2026-01-01' }] }));

      // `madeOn` is a date, not an instant. Read as local midnight and printed in UTC it comes out a day early east
      // of UTC — New Year's Day read as New Year's Eve — and the server's render and the hydrated one disagree.
      expect(text(el)).toContain('Made January 1, 2026');
      expect(text(el)).not.toContain('December 31, 2025');
    });

    it('shows one picture large in a lightbox and nothing else', async () => {
      const el = await open();

      Array.from(el.querySelectorAll<HTMLButtonElement>('button[pcButton]'))
        .find((button) => text(button).startsWith('View larger'))!
        .click();

      await settle();

      // The lightbox knows one picture: moving through a set is the consumer's, and this page offers no set.
      expect(document.querySelectorAll('pc-lightbox').length).toBe(1);
    });
  });

  describe('your check-in', () => {
    let session: ReturnType<typeof signal<SessionState>>;

    @Component({
      imports: [MadeItPanelComponent],
      template: '<pc-made-it-panel recipeId="r1" />',
    })
    class Host {}

    async function open(status: SessionState['status'] = 'signed-in'): Promise<HTMLElement> {
      session = signal<SessionState>(status === 'signed-in' ? { status: 'signed-in', displayName: 'Rob' } : { status });

      TestBed.configureTestingModule({
        providers: [
          provideRouter([{ path: 'recipes/soup', component: Host }]),
          { provide: MadeItsApiService, useValue: api },
          { provide: MediaApiService, useValue: media },
          { provide: SessionService, useValue: { session, ensureChecked: () => Promise.resolve() } },
        ],
      });

      harness = await RouterTestingHarness.create();
      await harness.navigateByUrl('/recipes/soup');
      await settle();
      return harness.routeNativeElement!;
    }

    it('asks a visitor to sign in, and asks the server nothing about anyone', async () => {
      const el = await open('signed-out');

      expect(text(el)).toContain('Sign in to say you made this');
      expect(el.querySelector<HTMLAnchorElement>('a[pcButton]')!.getAttribute('href')).toBe('/app/account/sign-in');
      expect(api.getMyMadeIt).not.toHaveBeenCalled();
    });

    it('reads a signed-in cook’s own check-in and offers it back to them', async () => {
      api.getMyMadeIt.and.resolveTo({
        ok: true,
        value: mine({ id: 'm1', madeOn: '2026-12-02', note: 'Lovely.', contentState: 'published', timesMade: 2 }),
      });

      const el = await open();

      expect(api.getMyMadeIt).toHaveBeenCalledOnceWith('r1');
      expect(el.querySelector<HTMLTextAreaElement>('textarea')!.value).toBe('Lovely.');
      expect(text(el)).toContain('You made this twice');
      expect(text(el)).toContain('What you showed is on this page.');
      expect(text(Array.from(el.querySelectorAll('button[pcButton]')).at(-1)!)).toBe('Save changes');
    });

    it('checks in and says what was shown is with the moderators', async () => {
      api.getMyMadeIt.and.resolveTo({ ok: true, value: mine() });
      api.writeMyMadeIt.and.resolveTo({
        ok: true,
        value: mine({ id: 'm1', madeOn: '2026-12-02', note: 'Great.', contentState: 'pending', timesMade: 1 }),
      });

      const el = await open();
      expect(text(Array.from(el.querySelectorAll('button[pcButton]')).at(-1)!)).toBe('I made this');

      el.querySelector<HTMLTextAreaElement>('textarea')!.value = 'Great.';
      el.querySelector<HTMLTextAreaElement>('textarea')!.dispatchEvent(new Event('input'));
      harness.fixture.detectChanges();

      Array.from(el.querySelectorAll<HTMLButtonElement>('button[pcButton]')).at(-1)!.click();
      await settle();

      expect(api.writeMyMadeIt).toHaveBeenCalledOnceWith('r1', 'Great.', []);
      expect(text(el)).toContain('is with the moderators');
      expect(text(el)).toContain('Your check-in is already counted');
    });

    it('shows the moderator’s words when what was shown was refused, and says the check-in still counts', async () => {
      api.getMyMadeIt.and.resolveTo({
        ok: true,
        value: mine({
          id: 'm1',
          madeOn: '2026-12-02',
          note: 'Not about this dish.',
          contentState: 'rejected',
          reason: 'That photograph is not of this recipe.',
          timesMade: 1,
        }),
      });

      const el = await open();

      expect(text(el)).toContain('That photograph is not of this recipe.');
      expect(text(el)).toContain('Your check-in still counts.');
    });

    it('names a picture on the check-in only once Media says it is ready', async () => {
      api.getMyMadeIt.and.resolveTo({ ok: true, value: mine() });
      api.writeMyMadeIt.and.resolveTo({
        ok: true,
        value: mine({ id: 'm1', madeOn: '2026-12-02', photos: [picture()], contentState: 'pending', timesMade: 1 }),
      });

      media.uploadReviewPhoto.and.resolveTo({
        ok: true,
        value: {
          id: 'a1',
          purpose: 'review-photo',
          status: 'scanned',
          altText: null,
          width: 0,
          height: 0,
          rejectionReason: null,
        },
      });

      media.get.and.resolveTo({
        ok: true,
        value: {
          id: 'a1',
          purpose: 'review-photo',
          status: 'ready',
          altText: null,
          width: 1600,
          height: 1200,
          rejectionReason: null,
        },
      });

      const el = await open();
      const file = new File([new Uint8Array([1, 2, 3])], 'soup.jpg', { type: 'image/jpeg' });
      const input = el.querySelector<HTMLInputElement>('pc-uploader input[type="file"]')!;

      Object.defineProperty(input, 'files', { configurable: true, value: { 0: file, length: 1, item: () => file } });
      input.dispatchEvent(new Event('change'));
      await settle();

      // The upload goes in as a review photograph, and nothing writes alt text from the recipe
      // (`.claude/rules/media.md`).
      expect(media.uploadReviewPhoto).toHaveBeenCalledOnceWith(file, null);
    });

    it('writes nothing until the server has said what today already holds', async () => {
      let answer: (value: { ok: true; value: MyMadeIt }) => void = () => {};
      api.getMyMadeIt.and.returnValue(new Promise((resolve) => (answer = resolve)));

      const el = await open();

      // The PUT replaces the day's check-in, so saving before this panel knows what the day holds would delete the
      // cook's note and their photographs. The save is held, and the wait is drawn rather than said.
      const save = Array.from(el.querySelectorAll<HTMLButtonElement>('button[pcButton]')).at(-1)!;
      expect(save.hasAttribute('disabled')).toBeTrue();
      expect(el.querySelector('pc-skeleton')).not.toBeNull();
      expect(el.querySelector('textarea')).toBeNull();

      save.click();
      await settle();
      expect(api.writeMyMadeIt).not.toHaveBeenCalled();

      answer({ ok: true, value: mine({ id: 'm1', madeOn: '2026-12-02', note: 'Held safe.', timesMade: 1 }) });
      await settle();

      expect(el.querySelector<HTMLTextAreaElement>('textarea')!.value).toBe('Held safe.');
    });

    it('says it could not read the check-in, offers to try again, and refuses to write meanwhile', async () => {
      api.getMyMadeIt.and.resolveTo({ ok: false, problem: NO_ANSWER });

      const el = await open();

      expect(text(el.querySelector('pc-notice[tone="error"]'))).toContain('couldn’t read your check-in');

      const retry = Array.from(el.querySelectorAll<HTMLButtonElement>('button[pcButton]')).at(-1)!;
      expect(text(retry)).toBe('Try again');
      expect(api.writeMyMadeIt).not.toHaveBeenCalled();

      api.getMyMadeIt.and.resolveTo({ ok: true, value: mine({ id: 'm1', madeOn: '2026-12-02', note: 'Back.' }) });
      retry.click();
      await settle();

      expect(el.querySelector<HTMLTextAreaElement>('textarea')!.value).toBe('Back.');
    });

    it('removing a photograph sends the note the server holds, not the one being typed', async () => {
      api.getMyMadeIt.and.resolveTo({
        ok: true,
        value: mine({
          id: 'm1',
          madeOn: '2026-12-02',
          note: 'Passed words.',
          photos: [picture()],
          contentState: 'published',
        }),
      });

      api.writeMyMadeIt.and.resolveTo({
        ok: true,
        value: mine({ id: 'm1', madeOn: '2026-12-02', note: 'Passed words.', photos: [] }),
      });

      const el = await open();

      el.querySelector<HTMLTextAreaElement>('textarea')!.value = 'Half-typed, not asked for.';
      el.querySelector<HTMLTextAreaElement>('textarea')!.dispatchEvent(new Event('input'));
      harness.fixture.detectChanges();

      Array.from(el.querySelectorAll<HTMLButtonElement>('button[pcButton]'))
        .find((button) => text(button).startsWith('Remove'))!
        .click();

      await settle();

      // A cook half-way through typing has not asked for those words to be judged.
      expect(api.writeMyMadeIt).toHaveBeenCalledOnceWith('r1', 'Passed words.', []);
    });

    it('names each Remove button by the photograph it takes down', async () => {
      api.getMyMadeIt.and.resolveTo({
        ok: true,
        value: mine({ id: 'm1', madeOn: '2026-12-02', photos: [picture('a1'), picture('a2')] }),
      });

      const el = await open();

      const named = Array.from(el.querySelectorAll<HTMLButtonElement>('button[pcButton]'))
        .map((button) => text(button))
        .filter((label) => label.startsWith('Remove'));

      // A destructive action that reads the same twice is one a screen reader cannot tell apart.
      expect(named).toEqual(['Remove photo 1 of 2', 'Remove photo 2 of 2']);
    });

    it('shows what the server said about the note beside the note', async () => {
      api.getMyMadeIt.and.resolveTo({ ok: true, value: mine() });
      api.writeMyMadeIt.and.resolveTo({
        ok: false,
        problem: {
          ...NO_ANSWER,
          status: 400,
          title: 'That note is too long.',
          fieldErrors: { note: ['Use at most 1000 characters.'] },
        },
      });

      const el = await open();
      el.querySelector<HTMLTextAreaElement>('textarea')!.value = 'Too much.';
      el.querySelector<HTMLTextAreaElement>('textarea')!.dispatchEvent(new Event('input'));
      harness.fixture.detectChanges();

      Array.from(el.querySelectorAll<HTMLButtonElement>('button[pcButton]')).at(-1)!.click();
      await settle();

      // Beside the field, not in a notice at the foot of the card (`DESIGN-SYSTEM.md`).
      expect(text(el.querySelector('pc-field'))).toContain('Use at most 1000 characters.');
    });

    it('says so when the write was refused and keeps what the cook typed', async () => {
      api.getMyMadeIt.and.resolveTo({ ok: true, value: mine() });
      api.writeMyMadeIt.and.resolveTo({ ok: false, problem: NO_ANSWER });

      const el = await open();
      el.querySelector<HTMLTextAreaElement>('textarea')!.value = 'Typed and not lost.';
      el.querySelector<HTMLTextAreaElement>('textarea')!.dispatchEvent(new Event('input'));
      harness.fixture.detectChanges();

      Array.from(el.querySelectorAll<HTMLButtonElement>('button[pcButton]')).at(-1)!.click();
      await settle();

      expect(el.querySelector('pc-notice[tone="error"]')).not.toBeNull();
      expect(el.querySelector<HTMLTextAreaElement>('textarea')!.value).toBe('Typed and not lost.');
    });
  });
});
