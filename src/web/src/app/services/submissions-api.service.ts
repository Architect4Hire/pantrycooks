import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';

import { Outcome } from '../models/account.models';
import {
  AssistKind,
  AuthorModerationPage,
  LinePreview,
  Submission,
  SubmissionAssist,
  SubmissionPage,
  decodeAuthorModerationPage,
  decodeLinePreviews,
  decodeSubmission,
  decodeSubmissionAssist,
  decodeSubmissionPage,
} from '../models/submission.models';
import { call } from './gateway-call';

const SUBMISSIONS = '/api/v1/me/submissions';
const DECISIONS = '/api/v1/me/moderation/decisions';

/** One ingredient line as the form sends it: an id keeps that line, no id adds one. */
export interface IngredientLineInput {
  readonly id?: string;
  readonly text: string;
}

/** One group of ingredients as the form sends it. */
export interface IngredientGroupInput {
  readonly id?: string;
  readonly name?: string | null;
  readonly lines: readonly IngredientLineInput[];
}

/** One step as the form sends it. */
export interface StepInput {
  readonly id?: string;
  readonly text: string;
  readonly pictureAssetId?: string | null;
  readonly timerSeconds?: number | null;
  readonly ingredientLineIds?: readonly string[];
}

/** One group of the method as the form sends it. */
export interface StepGroupInput {
  readonly id?: string;
  readonly name?: string | null;
  readonly steps: readonly StepInput[];
}

/** An exact fraction as a write sends it. */
export interface RationalInput {
  readonly numerator: number;
  readonly denominator: number;
}

/**
 * The measured batch as a write sends it, echoed back from what the server answered. A page composes none of this:
 * it carries the server's own figures so that a `PUT`, which clears what it omits, does not destroy a batch the
 * form never asked for.
 */
export interface BatchInput {
  readonly quantity: {
    readonly kind: string;
    readonly value?: RationalInput;
    readonly low?: RationalInput;
    readonly high?: RationalInput;
  };
  readonly unit: string | null;
  readonly unitText: string | null;
}

/**
 * What one save of a draft sends. Omitting `ingredientGroups` or `stepGroups` leaves the recipe's grouping, lines
 * and steps exactly as they are, so a step that only writes the details sends neither; everything else is replaced,
 * and a field left out is cleared.
 */
export interface SubmissionWrite {
  readonly title: string;
  readonly summary?: string | null;
  readonly heroPictureAssetId?: string | null;
  readonly galleryAssetIds?: readonly string[];
  readonly ingredientGroups?: readonly IngredientGroupInput[];
  readonly stepGroups?: readonly StepGroupInput[];
  readonly times?: { prepMinutes?: number | null; cookMinutes?: number | null; restMinutes?: number | null } | null;
  /**
   * What it makes. `batch` is echoed back from what the server answered, never composed here: the form does not ask
   * for a measured batch, and a `PUT` that omitted one would clear what another client had set.
   */
  readonly yield?: { text?: string | null; servings?: number | null; batch?: BatchInput | null } | null;
  readonly difficulty?: string | null;
  readonly taxonomy?: Readonly<Record<string, readonly string[]>> | null;
}

/**
 * A member's own recipes, through the gateway (CM-01, RP.3.5): Recipes' submission routes, and Community's read of
 * what was decided about them.
 *
 * Every route is the session's account's: the account is the cookie's, and nothing here sends or receives one.
 * There is no slug anywhere — a submission's slug is the server's, taken from the title (PC-306).
 *
 * Browser only. The SSR host never has a session (`.claude/rules/seo-ssr.md`), and nothing of a submission is ever
 * on a public page before moderation publishes it.
 */
@Injectable({ providedIn: 'root' })
export class SubmissionsApiService {
  private readonly http = inject(HttpClient);

  /** One page of the account's own submissions, newest change first, with what it has left to send. */
  list(cursor: string | null = null, limit?: number): Promise<Outcome<SubmissionPage>> {
    const query = new URLSearchParams();
    if (cursor) query.set('cursor', cursor);
    if (limit !== undefined) query.set('limit', String(limit));
    const suffix = query.size === 0 ? '' : `?${query}`;
    return call(this.http.get<unknown>(`${SUBMISSIONS}${suffix}`), decodeSubmissionPage);
  }

  /** One of them, in any state. */
  get(recipeId: string): Promise<Outcome<Submission>> {
    return call(this.http.get<unknown>(`${SUBMISSIONS}/${encodeURIComponent(recipeId)}`), decodeSubmission);
  }

  /** Starts a recipe, as a draft. */
  create(write: SubmissionWrite): Promise<Outcome<Submission>> {
    return call(this.http.post<unknown>(SUBMISSIONS, write), decodeSubmission);
  }

  /** Saves the draft, from the version it was read at. */
  save(recipeId: string, version: number, write: SubmissionWrite): Promise<Outcome<Submission>> {
    return call(
      this.http.put<unknown>(`${SUBMISSIONS}/${encodeURIComponent(recipeId)}`, { version, ...write }),
      decodeSubmission,
    );
  }

  /** Sends the draft for moderation, from the version its author read. */
  submit(recipeId: string, version: number): Promise<Outcome<Submission>> {
    return call(
      this.http.post<unknown>(`${SUBMISSIONS}/${encodeURIComponent(recipeId)}/submit`, { version }),
      decodeSubmission,
    );
  }

  /**
   * What the parser makes of lines as they are typed. Writes nothing, and belongs to no recipe: the same parser a
   * save runs, so the preview is what the save will store.
   */
  previewLines(lines: readonly string[]): Promise<Outcome<readonly LinePreview[]>> {
    if (lines.length === 0) return Promise.resolve({ ok: true, value: [] });
    return call(this.http.post<unknown>(`${SUBMISSIONS}/ingredient-lines/preview`, { lines }), decodeLinePreviews);
  }

  /**
   * What a model has proposed about this draft (AI-04, RP.3.6): the tags, the readings of the lines the parser was
   * unsure of, and the nutrition estimate. Always three, whether any was asked for or not.
   */
  assist(recipeId: string): Promise<Outcome<SubmissionAssist>> {
    return call(
      this.http.get<unknown>(`${SUBMISSIONS}/${encodeURIComponent(recipeId)}/ai-help`),
      decodeSubmissionAssist,
    );
  }

  /**
   * Asks for the draft to be read over, from the version its author read. The work goes to the AI service's queue
   * and the answers arrive by event, so this comes back at once with the proposals waiting.
   */
  askForAssist(recipeId: string, version: number): Promise<Outcome<SubmissionAssist>> {
    return call(
      this.http.post<unknown>(`${SUBMISSIONS}/${encodeURIComponent(recipeId)}/ai-help`, { version }),
      decodeSubmissionAssist,
    );
  }

  /**
   * Takes one proposal onto the recipe, from the version its author read. The only call that writes anything a
   * model proposed, and it is the author's own.
   */
  acceptAssist(recipeId: string, kind: AssistKind, version: number): Promise<Outcome<SubmissionAssist>> {
    return call(
      this.http.post<unknown>(
        `${SUBMISSIONS}/${encodeURIComponent(recipeId)}/ai-help/${encodeURIComponent(kind)}/accept`,
        { version },
      ),
      decodeSubmissionAssist,
    );
  }

  /** Puts one proposal aside. It writes nothing about the recipe, so it names no version. */
  dismissAssist(recipeId: string, kind: AssistKind): Promise<Outcome<SubmissionAssist>> {
    return call(
      this.http.delete<unknown>(`${SUBMISSIONS}/${encodeURIComponent(recipeId)}/ai-help/${encodeURIComponent(kind)}`),
      decodeSubmissionAssist,
    );
  }

  /**
   * What moderation has decided about this account's own submissions — Community's route, because the words a
   * moderator wrote stay in the service that holds them (PC-305). `subject` narrows it to one recipe.
   */
  decisions(subject: string | null = null): Promise<Outcome<AuthorModerationPage>> {
    const query = new URLSearchParams({ service: 'recipes' });
    if (subject) query.set('subject', subject);
    return call(this.http.get<unknown>(`${DECISIONS}?${query}`), decodeAuthorModerationPage);
  }
}
