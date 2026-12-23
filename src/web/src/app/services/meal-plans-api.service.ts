import { HttpClient, HttpHeaders } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';

import { Outcome } from '../models/account.models';
import { MealPlanWeek, Meal, Planned, decodeMealPlanWeek, decodePlanned } from '../models/meal-plan.models';
import { anyBody, call } from './gateway-call';

const plans = (slug: string): string => `/api/v1/households/${encodeURIComponent(slug)}/meal-plans`;
const week = (slug: string, weekStart: string): string => `${plans(slug)}/${encodeURIComponent(weekStart)}`;

/** What the page sends to plan a recipe: the day and meal, and the count and system its page was showing. */
export interface RecipeToPlan {
  readonly date: string;
  readonly meal: Meal;
  readonly recipeId: string;
  readonly servings: number | null;
  readonly units: string | null;
}

/**
 * A household's weekly meal plan, through the gateway (MP-01, RP.5.8). The household is the route's and the account the
 * session's; nothing else is sent. A week is named by the Monday it starts on, which the page chooses.
 */
@Injectable({ providedIn: 'root' })
export class MealPlansApiService {
  private readonly http = inject(HttpClient);

  /** One week: seven days, each with its four meals and what is planned in them. */
  week(slug: string, weekStart: string): Promise<Outcome<MealPlanWeek>> {
    return call(this.http.get<unknown>(week(slug, weekStart)), decodeMealPlanWeek);
  }

  /** `key` is the press's own: a second press, or a retry, with the same key plans nothing more. */
  plan(slug: string, weekStart: string, recipe: RecipeToPlan, key: string): Promise<Outcome<Planned>> {
    return call(
      this.http.post<unknown>(`${week(slug, weekStart)}/recipes`, recipe, {
        headers: new HttpHeaders({ 'Idempotency-Key': key }),
      }),
      decodePlanned,
    );
  }

  /** Moves a planned recipe to another day or meal of the same week; answers the week as it now reads. */
  move(slug: string, weekStart: string, slotId: string, date: string, meal: Meal): Promise<Outcome<MealPlanWeek>> {
    return call(
      this.http.put<unknown>(`${week(slug, weekStart)}/recipes/${encodeURIComponent(slotId)}`, { date, meal }),
      decodeMealPlanWeek,
    );
  }

  remove(slug: string, weekStart: string, slotId: string): Promise<Outcome<true>> {
    return call(this.http.delete<unknown>(`${week(slug, weekStart)}/recipes/${encodeURIComponent(slotId)}`), anyBody);
  }
}
