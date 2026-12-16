import {
  ChangeDetectionStrategy,
  Component,
  OnDestroy,
  afterNextRender,
  computed,
  inject,
  signal,
} from '@angular/core';
import { RouterLink } from '@angular/router';
import {
  PcBackLinkComponent,
  PcButtonComponent,
  PcCardComponent,
  PcFieldComponent,
  PcFormSectionComponent,
  PcNoticeComponent,
  PcPageHeadComponent,
  PcSkeletonComponent,
  PcStatusPillComponent,
  PcUploadItem,
  PcUploaderComponent,
} from '@pantry-cooks/ui';

import { Problem } from '../../../models/account.models';
import { MadeItPicture } from '../../../models/made-it.models';
import { MyProfile, PROFILE_LIMITS, ProfileContentState } from '../../../models/profile.models';
import { MediaApiService } from '../../../services/media-api.service';
import { ProfilesApiService } from '../../../services/profiles-api.service';
import { RecipePictureComponent } from '../../../public/recipe/recipe-picture.component';

/** How long the page waits for Media to finish the picture, and how often it asks. */
const PICTURE_POLL_MS = 1500;
const PICTURE_POLLS = 20;

/** Where the page is: it has not asked yet, it is asking, it could not ask, or the server has answered. */
type LoadState = 'loading' | 'failed' | 'ready';

/**
 * The account's own public profile (CM-08, RP.3.9): a **settings page** — the page head, one fixed place for what is
 * true of the whole page, and one card holding the form under one Save.
 *
 * **Nothing is written until the server has answered.** The `PUT` replaces the whole profile, so a write made while
 * the page does not know what the account already has would wipe a bio or a picture. The form and its Save are held
 * until the read answers, and a read that failed says so and offers to try again (RP.3.8's lesson,
 * `rp-3-8-made-it-check-ins.md`).
 *
 * **Nothing here is public.** A new name, sentence or picture goes to a moderator, and until a reading has been
 * passed there is no public page at all — which the page says in the server's own state rather than guessing. What a
 * moderator already passed stays on the public page while an edit waits.
 *
 * **The handle is chosen once.** The server says whether it may still be chosen (`handleEditable`); the page draws
 * the field only then, and never works it out from a null.
 *
 * **A cook shows their own picture.** It goes through the pipeline — uploaded as a `profile-photo`, scanned,
 * stripped and rendered — and is named on the profile only once Media says it is ready, so the page never sends one
 * the server would refuse.
 */
@Component({
  selector: 'pc-profile-editor',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    RouterLink,
    PcBackLinkComponent,
    PcButtonComponent,
    PcCardComponent,
    PcFieldComponent,
    PcFormSectionComponent,
    PcNoticeComponent,
    PcPageHeadComponent,
    PcSkeletonComponent,
    PcStatusPillComponent,
    PcUploaderComponent,
    RecipePictureComponent,
  ],
  templateUrl: './profile-editor.component.html',
  styleUrl: './profile-editor.component.scss',
})
export class ProfileEditorComponent implements OnDestroy {
  private readonly api = inject(ProfilesApiService);
  private readonly media = inject(MediaApiService);

  /** Every poll in flight, so a second upload cannot orphan the first's timer. */
  private readonly watching = new Set<ReturnType<typeof setTimeout>>();

  /** A picture that became ready while a write was in flight, named on the profile when that write finishes. */
  private waitingToAttach: string | null = null;

  protected readonly limits = PROFILE_LIMITS;

  /** What the server last said about this account's profile, or null before it has answered. */
  protected readonly mine = signal<MyProfile | null>(null);
  protected readonly state = signal<LoadState>('loading');

  protected readonly handle = signal('');
  protected readonly displayName = signal('');
  protected readonly bio = signal('');
  protected readonly picture = signal<MadeItPicture | null>(null);
  protected readonly uploads = signal<PcUploadItem[]>([]);
  protected readonly saving = signal(false);
  protected readonly saved = signal(false);
  protected readonly problem = signal<Problem | null>(null);

  /** Whether the handle may still be chosen: the server's answer, never worked out from a null. */
  protected readonly handleEditable = computed(() => this.mine()?.handleEditable ?? true);

  /** Where the account's profile stands, in the server's own word. */
  protected readonly contentState = computed<ProfileContentState | null>(() => this.mine()?.contentState ?? null);
  protected readonly reason = computed(() => this.mine()?.reason ?? null);

  /** Its public address, once it has one: the page links to it so its owner reads what a stranger reads. */
  protected readonly publicPath = computed(() => {
    const mine = this.mine();
    return mine?.handle !== null && mine?.publishedAt ? `/profiles/${mine.handle}` : null;
  });

  protected readonly canWrite = computed(() => this.state() === 'ready' && !this.saving());

  /** The server's own sentence about the whole write, when it was not about one field. */
  protected readonly problemMessage = computed(() => {
    const refused = this.problem();
    if (refused === null) return null;
    return this.fieldError('handle') ||
      this.fieldError('displayName') ||
      this.fieldError('bio') ||
      this.fieldError('pictureAssetId')
      ? null
      : refused.title;
  });

  protected readonly pictureError = computed(() => this.fieldError('pictureAssetId'));

  /** What the status pill says, in the words the state means for a cook. */
  protected readonly stateWords = computed(() => {
    switch (this.contentState()) {
      case 'pending':
        return 'With the moderators';
      case 'published':
        return 'On PantryCooks';
      case 'rejected':
        return 'Not published';
      case 'changes-requested':
        return 'Changes asked for';
      default:
        return '';
    }
  });

  protected readonly stateTone = computed(() => {
    switch (this.contentState()) {
      case 'pending':
        return 'progress' as const;
      case 'published':
        return 'success' as const;
      case 'rejected':
        return 'error' as const;
      case 'changes-requested':
        return 'warning' as const;
      default:
        return 'neutral' as const;
    }
  });

  constructor() {
    // Only in the browser, and only once: this page is never rendered on the server.
    afterNextRender(() => void this.load());
  }

  /** Reads this account's own profile. Until it answers, nothing may be written. */
  protected async load(): Promise<void> {
    this.state.set('loading');

    const answer = await this.api.getMyProfile();

    if (!answer.ok) {
      // Degraded, and said so: the `PUT` replaces the profile, so writing without knowing what it holds would wipe
      // a sentence or a picture its owner had already written.
      this.state.set('failed');
      return;
    }

    this.remember(answer.value);
    this.state.set('ready');
  }

  protected fieldError(path: string): string {
    return this.problem()?.fieldErrors?.[path]?.[0] ?? '';
  }

  protected typedHandle(event: Event): void {
    this.handle.set((event.target as HTMLInputElement).value);
  }

  protected typedName(event: Event): void {
    this.displayName.set((event.target as HTMLInputElement).value);
  }

  protected typedBio(event: Event): void {
    this.bio.set((event.target as HTMLTextAreaElement).value);
  }

  /** Saves the profile: a changed name, sentence or picture goes to a moderator. */
  protected save(): Promise<void> {
    return this.write({ pictureAssetId: this.picture()?.assetId ?? null, typed: true });
  }

  /**
   * Takes the picture off.
   *
   * The name and the sentence it carries are the ones the **server** holds, not the ones on screen: a cook
   * half-way through rewriting their bio has not asked for those words to be judged (RP.3.8's lesson,
   * `removing_a_photograph_sends_the_note_the_server_holds`).
   */
  protected removePicture(): Promise<void> {
    this.picture.set(null);
    return this.write({ pictureAssetId: null, typed: false });
  }

  protected async upload(files: FileList): Promise<void> {
    const file = Array.from(files)[0];
    if (file === undefined) return;

    const id = `${file.name}-${Date.now()}`;
    this.uploads.set([{ id, name: file.name, status: 'uploading' }]);

    // The uploader's words are the uploader's: nothing here writes alt text from a name
    // (`.claude/rules/media.md`).
    const uploaded = await this.media.uploadProfilePhoto(file, null);

    if (!uploaded.ok) {
      this.fail(id, 'It could not be uploaded.');
      return;
    }

    this.uploads.update((items) =>
      items.map((item) => (item.id === id ? { ...item, status: 'success' as const } : item)),
    );

    this.watchPicture(uploaded.value.id, id, 0);
  }

  protected removeUpload(id: string): void {
    this.uploads.update((items) => items.filter((item) => item.id !== id));
  }

  /**
   * Asks Media whether the picture has finished, and names it on the profile when it has. A profile may only name a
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
   * Names a ready picture on the profile. A write already in flight would drop it, so it waits for that one and goes
   * with the next (RP.3.8's lesson: a ready photograph must not be dropped silently).
   */
  private async attach(assetId: string): Promise<void> {
    if (!this.canWrite()) {
      this.waitingToAttach = assetId;
      return;
    }

    // The words the server holds, as a removal sends them: a picture finishing is not a cook asking for what they
    // have typed since to be judged.
    await this.write({ pictureAssetId: assetId, typed: false });
  }

  private fail(uploadId: string, message: string): void {
    this.uploads.update((items) =>
      items.map((item) => (item.id === uploadId ? { ...item, status: 'error' as const, errorMessage: message } : item)),
    );
  }

  /**
   * One write of the whole profile. `typed` says whose words it carries: the cook's own Save sends what is on
   * screen, and a write the cook did not ask for — a picture removed, a picture that has just finished — sends the
   * name and the sentence the server already holds.
   */
  private async write({ pictureAssetId, typed }: { pictureAssetId: string | null; typed: boolean }): Promise<void> {
    if (!this.canWrite()) return;

    this.saving.set(true);
    this.problem.set(null);
    this.saved.set(false);

    const held = this.mine();
    const bio = typed ? this.bio().trim() : (held?.bio ?? '');
    const displayName = typed ? this.displayName().trim() : (held?.displayName ?? '');

    const sent = {
      handle: this.handleEditable() ? this.handle().trim() : null,
      displayName,
      bio: bio.length === 0 ? null : bio,
      pictureAssetId,
    };

    const answer = await this.api.writeMyProfile(sent);

    this.saving.set(false);

    if (!answer.ok) {
      this.problem.set(answer.problem);
      return;
    }

    // What the cook has typed since is kept: a write of theirs is never undone by the answer to a write they did not
    // make (RP.3.8's lesson, `remember()`).
    this.remember(answer.value, {
      keepName: this.displayName().trim() !== sent.displayName,
      keepBio: this.bio().trim() !== (sent.bio ?? ''),
    });

    this.saved.set(true);

    const next = this.waitingToAttach;
    if (next !== null) {
      this.waitingToAttach = null;
      await this.attach(next);
    }
  }

  private remember(
    mine: MyProfile,
    keep: { keepName: boolean; keepBio: boolean } = { keepName: false, keepBio: false },
  ): void {
    this.mine.set(mine);
    this.handle.set(mine.handle ?? '');
    this.picture.set(mine.picture);
    this.uploads.set([]);

    if (!keep.keepName) this.displayName.set(mine.displayName ?? '');
    if (!keep.keepBio) this.bio.set(mine.bio ?? '');
  }

  ngOnDestroy(): void {
    for (const timer of this.watching) clearTimeout(timer);
    this.watching.clear();
  }
}
