import { TestBed } from '@angular/core/testing';
import { PLATFORM_ID, signal } from '@angular/core';
import { provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';

import { RecipeBoxStore } from '../../core/recipe-box/recipe-box.store';
import { NO_ANSWER, Outcome, Problem } from '../../models/account.models';
import {
  RecipeBoxEntry,
  RecipeBoxFolders,
  RecipeBoxPage,
  decodeRecipeBoxFolders,
  decodeRecipeBoxNote,
  decodeRecipeBoxPage,
  decodeRecipeBoxSaveStates,
} from '../../models/recipe-box.models';
import { RecipeBoxApiService } from '../../services/recipe-box-api.service';
import { SessionService, SessionState } from '../../services/session.service';
import { RecipeBoxComponent } from './recipe-box.component';

function entry(over: Partial<RecipeBoxEntry> = {}): RecipeBoxEntry {
  return {
    recipeId: 'r1',
    title: 'Weeknight traybake',
    available: true,
    slug: 'weeknight-traybake',
    picture: null,
    totalMinutes: 45,
    difficulty: 'easy',
    tested: true,
    folderId: null,
    folderName: null,
    note: null,
    savedAt: '2026-12-01T12:00:00Z',
    version: 1,
    ...over,
  };
}

function folders(over: Partial<RecipeBoxFolders> = {}): RecipeBoxFolders {
  return { folders: [], unsortedCount: 0, savedCount: 0, ...over };
}

function page(items: readonly RecipeBoxEntry[], nextCursor: string | null = null): RecipeBoxPage {
  return { items, nextCursor };
}

const refusal: Problem = { ...NO_ANSWER, code: 'recipes.recipe_box_save.not_found', title: 'Not in your box.' };

describe('recipe box models', () => {
  it('decodes a page, its folders, its states and a note', () => {
    const decoded = decodeRecipeBoxPage({
      items: [
        {
          recipeId: 'r1',
          title: 'Dal',
          available: true,
          slug: 'dal',
          picture: null,
          totalMinutes: 30,
          difficulty: 'easy',
          tested: false,
          folderId: null,
          folderName: null,
          note: 'Half the chilli.',
          savedAt: '2026-12-01T12:00:00Z',
          version: 2,
        },
      ],
      nextCursor: 'c1',
    });

    expect(decoded?.items[0].note).toBe('Half the chilli.');
    expect(decoded?.nextCursor).toBe('c1');

    expect(
      decodeRecipeBoxFolders({
        folders: [{ id: 'f1', name: 'Winter', count: 3, version: 1 }],
        unsortedCount: 1,
        savedCount: 4,
      })?.folders[0].count,
    ).toBe(3);
    expect(decodeRecipeBoxSaveStates({ items: [{ recipeId: 'r1', folderId: null, hasNote: true }] })?.[0].hasNote).toBe(
      true,
    );
    expect(decodeRecipeBoxNote({ recipeId: 'r1', text: null, version: 3 })?.version).toBe(3);
  });

  it('refuses an answer that is not one', () => {
    // A figure the server did not send is not a figure the page may draw (`.claude/rules/frontend.md`).
    expect(decodeRecipeBoxPage({ items: [{ recipeId: 'r1' }], nextCursor: null })).toBeNull();
    expect(decodeRecipeBoxPage({ items: 'none', nextCursor: null })).toBeNull();
    expect(decodeRecipeBoxFolders({ folders: [], unsortedCount: 'one', savedCount: 0 })).toBeNull();
    expect(decodeRecipeBoxNote({ recipeId: 'r1', text: null })).toBeNull();
  });
});

describe('RecipeBoxStore', () => {
  let api: jasmine.SpyObj<RecipeBoxApiService>;
  let session: ReturnType<typeof signal<SessionState>>;

  function setUp(status: SessionState['status'] = 'signed-in', platform: 'browser' | 'server' = 'browser') {
    api = jasmine.createSpyObj<RecipeBoxApiService>('RecipeBoxApiService', ['getSaveStates', 'save', 'unsave']);
    session = signal<SessionState>(status === 'signed-in' ? { status: 'signed-in', displayName: 'Rob' } : { status });

    TestBed.configureTestingModule({
      providers: [
        { provide: PLATFORM_ID, useValue: platform },
        { provide: RecipeBoxApiService, useValue: api },
        { provide: SessionService, useValue: { session, ensureChecked: () => Promise.resolve() } },
      ],
    });

    return TestBed.inject(RecipeBoxStore);
  }

  it('knows nothing until the server has answered, and nothing at all for a visitor who is not signed in', async () => {
    const store = setUp('signed-out');

    expect(store.saved('r1')).toBeNull();
    await store.watch(['r1']);

    expect(api.getSaveStates).not.toHaveBeenCalled();
    expect(store.saved('r1')).toBeNull();
  });

  it('asks nothing on the server, so a public page’s HTML is the same for every visitor', async () => {
    const store = setUp('signed-in', 'server');

    await store.watch(['r1']);

    expect(api.getSaveStates).not.toHaveBeenCalled();
    expect(store.signedIn()).toBe(false);
    expect(store.saved('r1')).toBeNull();
  });

  it('asks about a page of recipes once and answers false for the ones the server did not name', async () => {
    const store = setUp();
    api.getSaveStates.and.resolveTo({ ok: true, value: [{ recipeId: 'r1', folderId: 'f1', hasNote: true }] });

    await store.watch(['r1', 'r2', 'r1']);

    expect(api.getSaveStates).toHaveBeenCalledOnceWith(['r1', 'r2']);
    expect(store.saved('r1')).toBe(true);
    expect(store.saved('r2')).toBe(false);
    expect(store.state('r1')).toEqual({ saved: true, folderId: 'f1', hasNote: true });

    await store.watch(['r1', 'r2']);
    expect(api.getSaveStates).toHaveBeenCalledTimes(1);
  });

  it('takes the server’s answer as the new state, and keeps the old one when it refuses', async () => {
    const store = setUp();
    api.getSaveStates.and.resolveTo({ ok: true, value: [] });
    await store.watch(['r1']);

    api.save.and.resolveTo({ ok: true, value: entry({ recipeId: 'r1', folderId: 'f1', note: 'Mine.' }) });
    await store.toggle('r1');
    expect(store.state('r1')).toEqual({ saved: true, folderId: 'f1', hasNote: true });

    api.unsave.and.resolveTo({ ok: false, problem: refusal } as Outcome<true>);
    await store.toggle('r1');
    expect(store.saved('r1')).toBe(true);
    expect(store.problem()?.title).toBe('Not in your box.');

    api.unsave.and.resolveTo({ ok: true, value: true });
    await store.toggle('r1');
    expect(store.saved('r1')).toBe(false);
  });
});

describe('RecipeBoxComponent', () => {
  let api: jasmine.SpyObj<RecipeBoxApiService>;
  let harness: RouterTestingHarness;

  async function open(): Promise<HTMLElement> {
    TestBed.configureTestingModule({
      providers: [
        provideRouter([{ path: 'recipe-box', component: RecipeBoxComponent }]),
        { provide: RecipeBoxApiService, useValue: api },
        {
          provide: SessionService,
          useValue: {
            session: () => ({ status: 'signed-in', displayName: 'Rob' }),
            ensureChecked: () => Promise.resolve(),
          },
        },
      ],
    });

    harness = await RouterTestingHarness.create();
    await harness.navigateByUrl('/recipe-box');
    await harness.fixture.whenStable();
    harness.fixture.detectChanges();
    return harness.routeNativeElement!;
  }

  beforeEach(() => {
    api = jasmine.createSpyObj<RecipeBoxApiService>('RecipeBoxApiService', [
      'getBox',
      'getFolders',
      'getSaveStates',
      'move',
      'unsave',
      'getNote',
      'writeNote',
      'createFolder',
      'renameFolder',
      'deleteFolder',
    ]);
    api.getSaveStates.and.resolveTo({ ok: true, value: [] });
    api.getFolders.and.resolveTo({ ok: true, value: folders() });
  });

  afterEach(() => harness?.fixture.destroy());

  const text = (el: Element | null) => el?.textContent?.replace(/\s+/g, ' ').trim() ?? '';
  const buttonSaying = (el: HTMLElement, words: string) =>
    Array.from(el.querySelectorAll<HTMLButtonElement>('button')).find((button) => text(button).startsWith(words));

  it('opens with one page head and draws the server’s entries as cards', async () => {
    api.getBox.and.resolveTo({
      ok: true,
      value: page([entry(), entry({ recipeId: 'r2', title: 'Dal', slug: 'dal' })]),
    });
    api.getFolders.and.resolveTo({ ok: true, value: folders({ savedCount: 2, unsortedCount: 2 }) });

    const el = await open();

    expect(el.querySelectorAll('h1').length).toBe(1);
    expect(text(el.querySelector('h1'))).toBe('Your recipe box');
    expect(el.querySelectorAll('pc-recipe-card').length).toBe(2);

    // A recipe page is the public half's, so its link is a document load and not a routerLink.
    const link = el.querySelector<HTMLAnchorElement>('[pcRecipeCardTitle]')!;
    expect(link.getAttribute('href')).toBe('/recipes/weeknight-traybake');
  });

  it('keeps a recipe that is no longer available, names it as it was saved, and keeps its note', async () => {
    api.getBox.and.resolveTo({
      ok: true,
      value: page([
        entry({
          available: false,
          slug: null,
          picture: null,
          totalMinutes: null,
          difficulty: null,
          tested: false,
          note: 'Double the thyme.',
        }),
      ]),
    });

    const el = await open();

    expect(el.querySelectorAll('pc-recipe-card').length).toBe(0);
    expect(text(el.querySelector('pc-media-card pc-badge'))).toBe('No longer available');
    expect(text(el.querySelector('pc-media-card [pcMediaCardTitle]'))).toBe('Weeknight traybake');
    expect(text(el.querySelector('pc-media-card pc-notice'))).toContain('no longer available');
    expect(text(el.querySelector('pc-media-card dl'))).toContain('Double the thyme.');
    expect(el.querySelector('pc-media-card a')).toBeNull();
  });

  it('says what removing a recipe with a note costs before it does it', async () => {
    api.getBox.and.resolveTo({ ok: true, value: page([entry({ note: 'Half the sugar.' })]) });
    api.unsave.and.resolveTo({ ok: true, value: true });

    const el = await open();

    buttonSaying(el, 'Remove')!.click();
    harness.fixture.detectChanges();
    expect(api.unsave).not.toHaveBeenCalled();
    expect(text(buttonSaying(el, 'Remove it and the note')!)).toContain('Remove it and the note');

    buttonSaying(el, 'Keep it')!.click();
    harness.fixture.detectChanges();
    expect(buttonSaying(el, 'Remove it and the note')).toBeUndefined();

    buttonSaying(el, 'Remove')!.click();
    harness.fixture.detectChanges();
    buttonSaying(el, 'Remove it and the note')!.click();
    await harness.fixture.whenStable();
    harness.fixture.detectChanges();

    expect(api.unsave).toHaveBeenCalledOnceWith('r1');
    expect(el.querySelectorAll('pc-recipe-card').length).toBe(0);
  });

  it('shows a folder’s recipes when its chip is pressed, with the server’s counts', async () => {
    api.getBox.and.resolveTo({ ok: true, value: page([entry()]) });
    api.getFolders.and.resolveTo({
      ok: true,
      value: folders({
        folders: [{ id: 'f1', name: 'Winter', count: 1, version: 1 }],
        unsortedCount: 2,
        savedCount: 3,
      }),
    });

    const el = await open();
    const chips = Array.from(el.querySelectorAll<HTMLButtonElement>('[pcChip]'));

    expect(chips.map(text)).toEqual(['All recipes (3)', 'Unsorted (2)', 'Winter (1)']);
    expect(api.getBox).toHaveBeenCalledWith(null, null);

    chips[2].click();
    await harness.fixture.whenStable();
    expect(api.getBox).toHaveBeenCalledWith('f1', null);

    chips[1].click();
    await harness.fixture.whenStable();
    expect(api.getBox).toHaveBeenCalledWith('unsorted', null);
  });

  it('says an empty box is empty', async () => {
    api.getBox.and.resolveTo({ ok: true, value: page([]) });

    const el = await open();

    expect(text(el.querySelector('pc-empty-state'))).toContain('Your recipe box is empty');
  });

  it('says what went wrong with a refused read, and offers another try', async () => {
    api.getBox.and.resolveTo({ ok: false, problem: { ...NO_ANSWER, title: 'PantryCooks could not answer.' } });

    const el = await open();

    expect(text(el.querySelector('pc-list-shell'))).toContain('PantryCooks could not answer.');
    expect(buttonSaying(el, 'Try again')).toBeDefined();
  });

  it('deleting a folder says its recipes stay', async () => {
    api.getBox.and.resolveTo({ ok: true, value: page([entry()]) });
    api.getFolders.and.resolveTo({
      ok: true,
      value: folders({ folders: [{ id: 'f1', name: 'Winter', count: 2, version: 1 }], savedCount: 2 }),
    });
    api.deleteFolder.and.resolveTo({ ok: true, value: true });

    const el = await open();
    buttonSaying(el, 'Folders')!.click();
    harness.fixture.detectChanges();

    // The drawer moves its panel to <body> while open, so that is where its words are.
    const drawer = document.body.querySelector('[role="dialog"]')!;
    expect(text(drawer)).toContain('Deleting a folder keeps every recipe on it');

    const del = Array.from(drawer.querySelectorAll<HTMLButtonElement>('button')).find((button) =>
      text(button).startsWith('Delete'),
    )!;
    del.click();
    harness.fixture.detectChanges();
    expect(text(drawer.querySelector('pc-notice'))).toContain('stay in your box and become unsorted');

    Array.from(drawer.querySelectorAll<HTMLButtonElement>('button'))
      .find((button) => text(button) === 'Delete the folder')!
      .click();
    await harness.fixture.whenStable();

    expect(api.deleteFolder).toHaveBeenCalledOnceWith('f1');
  });
});
