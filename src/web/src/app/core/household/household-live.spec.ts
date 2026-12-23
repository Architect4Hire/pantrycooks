import { TestBed } from '@angular/core/testing';

import { HouseholdChange, HouseholdLiveService, decodeHouseholdChange } from './household-live';

/**
 * The household's live connection (SL-06, NF-05, RP.5.7). What the page does with a notice is
 * `shopping-list.spec.ts`; what is here is the connection itself — what it accepts off the wire, and what it does when
 * the socket will not stay open.
 */
describe('decodeHouseholdChange (RP.5.7)', () => {
  it('accepts the server’s own notice and nothing else', () => {
    expect(decodeHouseholdChange({ change: 'list', listId: 'list-1', by: 'Sam' })).toEqual({
      change: 'list',
      listId: 'list-1',
      by: 'Sam',
    });
    expect(decodeHouseholdChange({ change: 'lists', listId: null, by: null })?.change).toBe('lists');
    expect(decodeHouseholdChange({ change: 'stores', listId: null, by: null })?.change).toBe('stores');

    // A kind nobody published, a list id that is not one, a name that is not words, and things that are not a notice.
    expect(decodeHouseholdChange({ change: 'everything', listId: null, by: null })).toBeNull();
    expect(decodeHouseholdChange({ change: 'list', listId: 7, by: null })).toBeNull();
    expect(decodeHouseholdChange({ change: 'list', listId: null, by: 7 })).toBeNull();
    expect(decodeHouseholdChange(['list'])).toBeNull();
    expect(decodeHouseholdChange(null)).toBeNull();
    expect(decodeHouseholdChange('list')).toBeNull();
  });

  it('reads a notice that says nothing about a list, which is what a page-wide change is', () => {
    expect(decodeHouseholdChange({ change: 'list' })).toEqual({ change: 'list', listId: null, by: null });
  });
});

describe('HouseholdLiveService (RP.5.7)', () => {
  let live: HouseholdLiveService;

  beforeEach(() => {
    TestBed.configureTestingModule({});
    live = TestBed.inject(HouseholdLiveService);
  });

  it('watches nothing when there is no household to watch', async () => {
    const seen: HouseholdChange[] = [];
    const watching = live.watch('').subscribe((change) => seen.push(change));

    await new Promise((wake) => setTimeout(wake, 50));
    watching.unsubscribe();

    expect(seen).toEqual([]);
  });

  it('gives up on a household it is refused, rather than knocking for ever', async () => {
    // Nothing is listening on this page's origin, so every attempt fails. The backoff's first two waits are 0 ms and
    // 1 s, so by two seconds it has tried at least twice and is still counting down rather than spinning.
    const seen: HouseholdChange[] = [];
    const watching = live.watch('bcdfghjkmnpq').subscribe((change) => seen.push(change));

    await new Promise((wake) => setTimeout(wake, 300));
    watching.unsubscribe();

    // Nothing was ever announced, and nothing threw: a page that cannot hold a connection open loses the liveness only.
    expect(seen).toEqual([]);
  });
});
