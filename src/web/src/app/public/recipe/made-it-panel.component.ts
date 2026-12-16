import {
  ChangeDetectionStrategy,
  Component,
  OnDestroy,
  afterNextRender,
  computed,
  inject,
  input,
  signal,
} from '@angular/core';
import {
  PcButtonComponent,
  PcFieldComponent,
  PcIconComponent,
  PcNoticeComponent,
  PcSkeletonComponent,
  PcTopicCardComponent,
  PcUploadItem,
  PcUploaderComponent,
} from '@pantry-cooks/ui';

import { Problem } from '../../models/account.models';
import { MadeItPicture, MyMadeIt } from '../../models/made-it.models';
import { MadeItsApiService } from '../../services/made-its-api.service';
import { MediaApiService } from '../../services/media-api.service';
import { SessionService } from '../../services/session.service';
import { RecipePictureComponent } from './recipe-picture.component';
import { SIGN_IN_HREF } from './kitchen-panel.component';
import { madeOnWords, timesMadeWords } from './recipe-words';

/** The longest note Community takes, so the field says so before the server has to. */
export const MAX_NOTE_LENGTH = 1000;

/** How many photographs one check-in shows, as Community bounds it (`MadeItBounds.MaxPhotos`). */
export const MAX_PHOTOS = 4;

/** How long the panel waits for Media to finish a picture, and how often it asks. */
const PICTURE_POLL_MS = 1500;
const PICTURE_POLLS = 20;

/** Where the panel is: it has not asked yet, it is asking, it could not ask, or the server has answered. */
type PanelState = 'loading' | 'failed' | 'ready';

/**
 * The recipe page's "I made this" card (CM-04, RP.3.8): check in, and show what you made.
 *
 * **Nothing personal on the server.** The server renders the signed-out prompt for every visitor, because it never
 * has the session (`.claude/rules/seo-ssr.md`), so the HTML a crawler and a shared cache see is the same for
 * everyone. Once the page is in the browser it asks the gateway who is signed in and reads this account's own
 * check-in for today.
 *
 * **Nothing is written until the server has answered.** The `PUT` replaces the day's check-in, so a write made while
 * this panel does not know what the day already holds would delete a cook's note and their photographs. The form and
 * its save are therefore held until the read has answered, and a read that failed says so and offers to try again
 * (`.claude/rules/frontend.md`: every data surface has loading, degraded and error states, and unsaved edits survive
 * a recoverable error).
 *
 * **The check-in counts; what it shows waits.** A check-in is in the recipe's count the moment it is written, and its
 * note and photographs go to a moderator first — which this card says, in the server's own state, rather than
 * guessing. What a moderator already passed stays in the gallery while an edit waits.
 *
 * **A cook shows their own photographs.** Each goes through the pipeline — uploaded as a `review-photo`, scanned,
 * stripped and rendered — and is named on the check-in only once Media says it is ready, so the page never sends one
 * the server would refuse.
 */
@Component({
  selector: 'pc-made-it-panel',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    PcButtonComponent,
    PcFieldComponent,
    PcIconComponent,
    PcNoticeComponent,
    PcSkeletonComponent,
    PcTopicCardComponent,
    PcUploaderComponent,
    RecipePictureComponent,
  ],
  templateUrl: './made-it-panel.component.html',
  styleUrl: './made-it-panel.component.scss',
})
export class MadeItPanelComponent implements OnDestroy {
  readonly recipeId = input.required<string>();

  private readonly api = inject(MadeItsApiService);
  private readonly media = inject(MediaApiService);
  private readonly session = inject(SessionService);

  /** Every poll in flight, so a second upload cannot orphan the first's timer. */
  private readonly watching = new Set<ReturnType<typeof setTimeout>>();

  /** A picture that became ready while a write was in flight, attached when that write finishes. */
  private readonly waitingToAttach: string[] = [];

  protected readonly signInHref = SIGN_IN_HREF;
  protected readonly maxLength = MAX_NOTE_LENGTH;
  protected readonly maxPhotos = MAX_PHOTOS;

  /** What the server last said about this account's check-in for today, or null before it has answered. */
  protected readonly mine = signal<MyMadeIt | null>(null);
  protected readonly state = signal<PanelState>('loading');
  protected readonly note = signal('');
  /** Whether the note on screen differs from the one the server holds, so a save is never undone by an answer. */
  protected readonly noteDirty = signal(false);
  protected readonly photos = signal<readonly MadeItPicture[]>([]);
  protected readonly uploads = signal<PcUploadItem[]>([]);
  protected readonly saving = signal(false);
  protected readonly problem = signal<Problem | null>(null);
  protected readonly saved = signal(false);

  protected readonly signedIn = computed(() => this.session.session().status === 'signed-in');

  /** The state the server says this account's content is in; nothing is assumed and then corrected. */
  protected readonly contentState = computed(() => this.mine()?.contentState ?? 'none');
  protected readonly reason = computed(() => this.mine()?.reason ?? null);
  protected readonly checkedInToday = computed(() => (this.mine()?.id ?? null) !== null);
  protected readonly timesMade = computed(() => timesMadeWords(this.mine()?.timesMade ?? 0));
  protected readonly madeOn = computed(() => madeOnWords(this.mine()?.madeOn ?? null));

  /** The server's own sentence about the whole write, when it was not about one field. */
  protected readonly problemMessage = computed(() => {
    const refused = this.problem();
    return refused === null || this.noteError() !== '' ? null : refused.title;
  });

  /** What the server said about the note itself, shown beside the note (`DESIGN-SYSTEM.md`: errors sit by the field). */
  protected readonly noteError = computed(() => this.problem()?.fieldErrors?.['note']?.[0] ?? '');

  /** What it said about the photographs, shown beside the uploader. */
  protected readonly photoError = computed(() => {
    const errors = this.problem()?.fieldErrors ?? {};
    const named = Object.keys(errors).find((path) => path.startsWith('photoAssetIds'));
    return named === undefined ? '' : (errors[named]?.[0] ?? '');
  });

  protected readonly canWrite = computed(() => this.state() === 'ready' && !this.saving());
  protected readonly canAddPhoto = computed(() => this.canWrite() && this.photos().length < MAX_PHOTOS);

  constructor() {
    // Only in the browser, and only once: the server has no session to ask about.
    afterNextRender(() => void this.load());
  }

  /** Reads this account's own check-in for today. Until it answers, nothing may be written. */
  protected async load(): Promise<void> {
    await this.session.ensureChecked();
    if (!this.signedIn()) return;

    this.state.set('loading');

    const answer = await this.api.getMyMadeIt(this.recipeId());

    if (!answer.ok) {
      // Degraded, and said so: the `PUT` replaces the day's check-in, so writing without knowing what the day holds
      // would delete this cook's note and their photographs.
      this.state.set('failed');
      return;
    }

    this.remember(answer.value);
    this.state.set('ready');
  }

  protected typed(event: Event): void {
    this.note.set((event.target as HTMLTextAreaElement).value);
    this.noteDirty.set(true);
  }

  /** Checks in for today, or saves a change to today's note and photographs. */
  protected save(): Promise<void> {
    return this.write(this.typedNote(), this.photos());
  }

  protected removePhoto(assetId: string): Promise<void> {
    const kept = this.photos().filter((photo) => photo.assetId !== assetId);
    this.photos.set(kept);

    // Taking down your own photograph needs no moderator, so the write goes straight through — and the gallery loses
    // it at once, as clearing a note does. The note it carries is the one the server already holds: a cook who was
    // half-way through typing has not asked for those words to be judged.
    return this.write(this.savedNote(), kept);
  }

  protected async upload(files: FileList): Promise<void> {
    for (const file of Array.from(files)) {
      if (this.photos().length >= MAX_PHOTOS) return;

      const id = `${file.name}-${Date.now()}`;
      this.uploads.update((items) => [...items, { id, name: file.name, status: 'uploading' }]);

      // The uploader's words are the uploader's: nothing here writes alt text from the recipe's title
      // (`.claude/rules/media.md`).
      const uploaded = await this.media.uploadReviewPhoto(file, null);

      if (!uploaded.ok) {
        this.fail(id, 'It could not be uploaded.');
        continue;
      }

      this.uploads.update((items) =>
        items.map((item) => (item.id === id ? { ...item, status: 'success' as const } : item)),
      );

      this.watchPicture(uploaded.value.id, id, 0);
    }
  }

  protected removeUpload(id: string): void {
    this.uploads.update((items) => items.filter((item) => item.id !== id));
  }

  /**
   * Asks Media whether the picture has finished, and names it on the check-in when it has. A check-in may only name a
   * picture the pipeline has made ready, so the page waits rather than sending one the server would refuse.
   */
  private watchPicture(assetId: string, uploadId: string, attempt: number): void {
    if (attempt >= PICTURE_POLLS) {
      this.fail(uploadId, 'It is taking a while. Try adding it again in a moment.');
      return;
    }

    const timer = setTimeout(async () => {
      this.watching.delete(timer);

      const asset = await this.media.get(assetId);

      if (!asset.ok) {
        // Said rather than left at "success" for ever: an upload nothing is happening to reads as one that worked.
        this.fail(uploadId, 'PantryCooks could not check on it. Try adding it again in a moment.');
        return;
      }

      if (asset.value.status === 'ready') {
        this.removeUpload(uploadId);
        await this.attach(assetId);
        return;
      }

      if (asset.value.status === 'rejected') {
        this.fail(uploadId, 'That picture could not be used. Try another.');
        return;
      }

      this.watchPicture(assetId, uploadId, attempt + 1);
    }, PICTURE_POLL_MS);

    this.watching.add(timer);
  }

  /**
   * Names a ready picture on today's check-in. A write already in flight would drop it, so it waits for that one and
   * goes with the next.
   */
  private async attach(assetId: string): Promise<void> {
    if (!this.canWrite()) {
      this.waitingToAttach.push(assetId);
      return;
    }

    await this.write(this.savedNote(), this.photos(), assetId);
  }

  private fail(uploadId: string, message: string): void {
    this.uploads.update((items) =>
      items.map((item) => (item.id === uploadId ? { ...item, status: 'error' as const, errorMessage: message } : item)),
    );
  }

  /** The note as the cook has it on screen, or null for none. */
  private typedNote(): string | null {
    const written = this.note().trim();
    return written.length === 0 ? null : written;
  }

  /** The note the server already holds, which is what a write the cook did not ask for carries. */
  private savedNote(): string | null {
    return this.mine()?.note ?? null;
  }

  /**
   * One write of today's check-in. `addedAssetId` is a picture that has just become ready, appended to the ids the
   * server already holds — the server answers the drawn pictures back, so the panel never builds one itself.
   */
  private async write(note: string | null, photos: readonly MadeItPicture[], addedAssetId?: string): Promise<void> {
    if (!this.canWrite()) return;

    this.saving.set(true);
    this.problem.set(null);
    this.saved.set(false);

    const assetIds = [...photos.map((photo) => photo.assetId), ...(addedAssetId ? [addedAssetId] : [])];
    const answer = await this.api.writeMyMadeIt(this.recipeId(), note, assetIds);

    this.saving.set(false);

    if (!answer.ok) {
      this.problem.set(answer.problem);
      return;
    }

    // The note on screen is kept when the cook has been typing since: a write of theirs is never undone by an
    // answer to a write they did not make.
    this.remember(answer.value, this.noteDirty() && note !== this.typedNote());
    this.saved.set(true);

    const next = this.waitingToAttach.shift();
    if (next !== undefined) await this.attach(next);
  }

  private remember(mine: MyMadeIt, keepTypedNote = false): void {
    this.mine.set(mine);
    this.photos.set(mine.photos);

    if (keepTypedNote) return;

    this.note.set(mine.note ?? '');
    this.noteDirty.set(false);
  }

  ngOnDestroy(): void {
    for (const timer of this.watching) clearTimeout(timer);
    this.watching.clear();
  }
}
