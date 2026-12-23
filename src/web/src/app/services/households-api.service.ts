import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';

import { Outcome } from '../models/account.models';
import {
  Household,
  Households,
  InvitationMade,
  InvitationPreview,
  decodeHousehold,
  decodeHouseholds,
  decodeInvitationMade,
  decodeInvitationPreview,
} from '../models/household.models';
import { anyBody, call } from './gateway-call';

const HOUSEHOLDS = '/api/v1/households';
const INVITATIONS = '/api/v1/me/household-invitations';

const at = (slug: string): string => `${HOUSEHOLDS}/${encodeURIComponent(slug)}`;

/**
 * Household's routes, through the gateway (AC-02, RP.5.1). The account is the session's: nothing here sends one. An
 * invitation's token goes in the body and never in a URL, which would be written to logs.
 */
@Injectable({ providedIn: 'root' })
export class HouseholdsApiService {
  private readonly http = inject(HttpClient);

  /** Every household this account is in, its personal one first. */
  list(): Promise<Outcome<Households>> {
    return call(this.http.get<unknown>(HOUSEHOLDS), decodeHouseholds);
  }

  create(name: string, yourName: string): Promise<Outcome<Household>> {
    return call(this.http.post<unknown>(HOUSEHOLDS, { name, yourName }), decodeHousehold);
  }

  get(slug: string): Promise<Outcome<Household>> {
    return call(this.http.get<unknown>(at(slug)), decodeHousehold);
  }

  rename(slug: string, version: number, name: string): Promise<Outcome<Household>> {
    return call(this.http.put<unknown>(at(slug), { version, name }), decodeHousehold);
  }

  /** Changes what this account is called in the household. */
  renameYourself(slug: string, name: string): Promise<Outcome<Household>> {
    return call(this.http.put<unknown>(`${at(slug)}/members/me`, { name }), decodeHousehold);
  }

  removeMember(slug: string, memberId: string): Promise<Outcome<Household>> {
    return call(this.http.delete<unknown>(`${at(slug)}/members/${encodeURIComponent(memberId)}`), decodeHousehold);
  }

  makeOwner(slug: string, memberId: string): Promise<Outcome<Household>> {
    return call(
      this.http.post<unknown>(`${at(slug)}/members/${encodeURIComponent(memberId)}/make-owner`, {}),
      decodeHousehold,
    );
  }

  /** Leaves the household. The last person out closes it. */
  leave(slug: string): Promise<Outcome<true>> {
    return call(this.http.post<unknown>(`${at(slug)}/leave`, {}), anyBody);
  }

  /** Invites one person: by email with an address, otherwise a link to pass on. */
  invite(slug: string, email: string | null): Promise<Outcome<InvitationMade>> {
    return call(this.http.post<unknown>(`${at(slug)}/invitations`, { email }), decodeInvitationMade);
  }

  cancelInvitation(slug: string, invitationId: string): Promise<Outcome<true>> {
    return call(this.http.delete<unknown>(`${at(slug)}/invitations/${encodeURIComponent(invitationId)}`), anyBody);
  }

  preview(token: string): Promise<Outcome<InvitationPreview>> {
    return call(this.http.post<unknown>(`${INVITATIONS}/preview`, { token }), decodeInvitationPreview);
  }

  accept(token: string, yourName: string): Promise<Outcome<Household>> {
    return call(this.http.post<unknown>(`${INVITATIONS}/accept`, { token, yourName }), decodeHousehold);
  }
}
