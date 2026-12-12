import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';

import { NO_ANSWER } from '../../models/account.models';
import { RecipeBoxEntry, RecipeBoxFolders, RecipeBoxNote } from '../../models/recipe-box.models';
import { RecipeBoxApiService } from '../../services/recipe-box-api.service';
import { SessionService, SessionState } from '../../services/session.service';
import { RecipeBoxPanelComponent } from './recipe-box-panel.component';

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

const noFolders: RecipeBoxFolders = { folders: [], unsortedCount: 0, savedCount: 0 };

@Component({
  imports: [RecipeBoxPanelComponent],
  template: '<pc-recipe-box-panel recipeId="r1" title="Weeknight traybake" />',
})
class Host {}

describe('RecipeBoxPanelComponent', () => {
  let api: jasmine.SpyObj<RecipeBoxApiService>;
  let session: ReturnType<typeof signal<SessionState>>;
  let harness: RouterTestingHarness;

  /** Through the router, so the panel's `afterNextRender` runs as it does on a real page. */
  async function open(status: SessionState['status'] = 'signed-in'): Promise<HTMLElement> {
    session = signal<SessionState>(status === 'signed-in' ? { status: 'signed-in', displayName: 'Rob' } : { status });

    TestBed.configureTestingModule({
      providers: [
        provideRouter([{ path: 'recipes/weeknight-traybake', component: Host }]),
        { provide: RecipeBoxApiService, useValue: api },
        { provide: SessionService, useValue: { session, ensureChecked: () => Promise.resolve() } },
      ],
    });

    harness = await RouterTestingHarness.create();
    await harness.navigateByUrl('/recipes/weeknight-traybake');
    await settle();
    return harness.routeNativeElement!;
  }

  /**
   * Lets the panel's own reads finish. It asks who is signed in, then what this account has saved, then for its
   * folders — three awaits inside one after-render callback, which is more than one stable point.
   */
  async function settle(): Promise<void> {
    for (let round = 0; round < 8; round++) {
      await harness.fixture.whenStable();
      await Promise.resolve();
      harness.fixture.detectChanges();
    }
  }

  beforeEach(() => {
    api = jasmine.createSpyObj<RecipeBoxApiService>('RecipeBoxApiService', [
      'getSaveStates',
      'getFolders',
      'save',
      'unsave',
      'move',
      'getNote',
      'writeNote',
    ]);
    api.getSaveStates.and.resolveTo({ ok: true, value: [] });
    api.getFolders.and.resolveTo({ ok: true, value: noFolders });
  });

  afterEach(() => harness?.fixture.destroy());

  const text = (el: Element | null) => el?.textContent?.replace(/\s+/g, ' ').trim() ?? '';
  const buttonSaying = (el: HTMLElement, words: string) =>
    Array.from(el.querySelectorAll<HTMLButtonElement>('button')).find((button) => text(button).startsWith(words));

  it('asks a visitor who is not signed in to sign in, and asks the server nothing', async () => {
    const el = await open('signed-out');

    expect(text(el.querySelector('pc-topic-card'))).toContain('Sign in to save this recipe');
    expect(el.querySelector<HTMLAnchorElement>('a[pcButton]')!.getAttribute('href')).toBe('/app/account/sign-in');
    expect(api.getSaveStates).not.toHaveBeenCalled();
    expect(buttonSaying(el, 'Save this recipe')).toBeUndefined();
  });

  it('offers the save to a signed-in cook who has not saved it, and takes the server’s answer', async () => {
    api.save.and.resolveTo({ ok: true, value: entry() });

    const el = await open();
    expect(api.getSaveStates).toHaveBeenCalledOnceWith(['r1']);

    buttonSaying(el, 'Save this recipe')!.click();
    await harness.fixture.whenStable();
    harness.fixture.detectChanges();

    expect(api.save).toHaveBeenCalledOnceWith('r1', null);
    expect(text(el.querySelector('.saved'))).toContain('Saved.');
    expect(buttonSaying(el, 'Add a note')).toBeDefined();
  });

  it('says where it is shelved and says what went wrong when a save is refused', async () => {
    api.getSaveStates.and.resolveTo({ ok: true, value: [{ recipeId: 'r1', folderId: 'f1', hasNote: true }] });
    api.getFolders.and.resolveTo({
      ok: true,
      value: { folders: [{ id: 'f1', name: 'Winter', count: 1, version: 1 }], unsortedCount: 0, savedCount: 1 },
    });
    api.unsave.and.resolveTo({ ok: false, problem: { ...NO_ANSWER, title: 'PantryCooks could not answer.' } });

    const el = await open();

    expect(text(el.querySelector('.saved'))).toContain('Saved to Winter.');
    expect(text(el.querySelector('pc-menu-select'))).toContain('Winter');
    expect(buttonSaying(el, 'Edit your note')).toBeDefined();

    // It has a note, so removing it asks first.
    buttonSaying(el, 'Remove from your box')!.click();
    harness.fixture.detectChanges();
    expect(text(el.querySelector('pc-notice'))).toContain('Your note on this recipe goes with it');
    expect(api.unsave).not.toHaveBeenCalled();

    buttonSaying(el, 'Remove it and the note')!.click();
    await harness.fixture.whenStable();
    harness.fixture.detectChanges();

    expect(api.unsave).toHaveBeenCalledOnceWith('r1');
    expect(text(el.querySelector('pc-notice'))).toContain('PantryCooks could not answer.');
    expect(text(el.querySelector('.saved'))).toContain('Saved to Winter.');
  });

  it('removes a recipe with no note without asking', async () => {
    api.getSaveStates.and.resolveTo({ ok: true, value: [{ recipeId: 'r1', folderId: null, hasNote: false }] });
    api.unsave.and.resolveTo({ ok: true, value: true });

    const el = await open();

    buttonSaying(el, 'Remove from your box')!.click();
    await harness.fixture.whenStable();
    harness.fixture.detectChanges();

    expect(api.unsave).toHaveBeenCalledOnceWith('r1');
    expect(buttonSaying(el, 'Save this recipe')).toBeDefined();
  });

  it('writes the note in a drawer, from the version it read', async () => {
    api.getSaveStates.and.resolveTo({ ok: true, value: [{ recipeId: 'r1', folderId: null, hasNote: false }] });
    api.getNote.and.resolveTo({ ok: true, value: { recipeId: 'r1', text: null, version: 3 } as RecipeBoxNote });
    api.writeNote.and.resolveTo({ ok: true, value: { recipeId: 'r1', text: 'Half the sugar.', version: 4 } });

    const el = await open();
    buttonSaying(el, 'Add a note')!.click();
    await harness.fixture.whenStable();
    harness.fixture.detectChanges();

    const panel = document.body.querySelector('[role="dialog"]')!;
    expect(text(panel)).toContain('Private to you, on Weeknight traybake');

    const field = panel.querySelector<HTMLTextAreaElement>('textarea')!;
    field.value = 'Half the sugar.';
    field.dispatchEvent(new Event('input'));
    harness.fixture.detectChanges();

    Array.from(panel.querySelectorAll<HTMLButtonElement>('button'))
      .find((button) => text(button).startsWith('Save the note'))!
      .click();
    await harness.fixture.whenStable();
    harness.fixture.detectChanges();

    expect(api.writeNote).toHaveBeenCalledOnceWith('r1', 3, 'Half the sugar.');
    expect(document.body.querySelector('[role="dialog"]')).toBeNull();
  });

  it('offers typed words back rather than dropping them when the drawer is asked to close', async () => {
    api.getSaveStates.and.resolveTo({ ok: true, value: [{ recipeId: 'r1', folderId: null, hasNote: false }] });
    api.getNote.and.resolveTo({ ok: true, value: { recipeId: 'r1', text: null, version: 1 } });

    const el = await open();
    buttonSaying(el, 'Add a note')!.click();
    await harness.fixture.whenStable();
    harness.fixture.detectChanges();

    const panel = document.body.querySelector('[role="dialog"]')!;
    const field = panel.querySelector<HTMLTextAreaElement>('textarea')!;
    field.value = 'Something typed.';
    field.dispatchEvent(new Event('input'));
    harness.fixture.detectChanges();

    Array.from(panel.querySelectorAll<HTMLButtonElement>('button'))
      .find((button) => text(button) === 'Cancel')!
      .click();
    harness.fixture.detectChanges();

    expect(text(panel)).toContain('You have changes you have not saved');
    expect(document.body.querySelector('[role="dialog"]')).not.toBeNull();
  });
});
