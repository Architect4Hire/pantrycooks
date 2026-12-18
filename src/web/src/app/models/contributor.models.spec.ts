import { decodeContributorByline, decodeContributorBylines } from './byline.models';
import { decodeContributorDesk, decodePublicContributor } from './contributor.models';

/**
 * What the contributor decoders accept and refuse (ED-09, RP.4.3). Nothing here is trusted because a response said
 * so: an answer the page cannot read is refused at the boundary rather than drawn half-way.
 */
describe('the contributor decoders (ED-09, RP.4.3)', () => {
  const page = {
    slug: 'ana-reyes',
    name: 'Ana Reyes',
    bio: 'Ana writes about bread.',
    origin: 'staff',
    externalUrl: null,
    publishedAt: '2026-03-02T12:00:00Z',
  };

  it('reads a published page, and nulls every field the server left out', () => {
    expect(decodePublicContributor(page)).toEqual({ ...page, origin: 'staff' });
    expect(decodePublicContributor({ slug: 'ana-reyes', name: 'Ana Reyes', origin: 'guest' })).toEqual({
      slug: 'ana-reyes',
      name: 'Ana Reyes',
      bio: null,
      origin: 'guest',
      externalUrl: null,
      publishedAt: null,
    });
  });

  it('refuses an origin this build does not know, rather than drawing a blank under the name', () => {
    // The page says what a reader is told from the server's own word, so a word it has no sentence for is an answer
    // it cannot draw.
    expect(decodePublicContributor({ ...page, origin: 'partner' })).toBeNull();
    expect(decodePublicContributor({ ...page, name: 42 })).toBeNull();
    expect(decodePublicContributor(null)).toBeNull();
    expect(decodePublicContributor([page])).toBeNull();
  });

  it('reads a byline, and an answer with none at all as nobody credited', () => {
    const name = { id: 'c1', slug: 'ana-reyes', name: 'Ana Reyes', linked: true };

    expect(decodeContributorByline(name)).toEqual(name);
    expect(decodeContributorBylines([name])).toEqual([name]);

    // An optional field an older answer does not carry reads as none, rather than refusing the whole piece.
    expect(decodeContributorBylines(undefined)).toEqual([]);
    expect(decodeContributorBylines(null)).toEqual([]);
  });

  it('refuses a byline whose link state is not a flag', () => {
    // `linked` is the whole of "a byline links to a profile only when it is public", so a string where a boolean
    // belongs is not something to guess at.
    expect(decodeContributorByline({ id: 'c1', slug: 'ana-reyes', name: 'Ana Reyes', linked: 'true' })).toBeNull();
    expect(decodeContributorBylines([{ id: 'c1', slug: 'ana-reyes', name: 'Ana Reyes' }])).toBeNull();
    expect(decodeContributorBylines('ana-reyes')).toBeNull();
  });

  it('refuses a desk page with a row it cannot read, rather than a page missing one contributor', () => {
    const row = {
      item: {
        id: 'c1',
        kind: 'contributor',
        state: 'draft',
        title: 'Ana Reyes',
        slug: 'ana-reyes',
        summary: null,
        writerAccountId: null,
        byline: [],
        createdAt: '2026-12-10T09:00:00Z',
        updatedAt: '2026-12-10T09:00:00Z',
        scheduledFor: null,
        publishedAt: null,
        version: 1,
        available: [],
        editable: true,
      },
      origin: 'staff',
      externalUrl: null,
      mine: false,
      claimed: false,
    };

    expect(decodeContributorDesk({ contributors: [row], nextCursor: null })?.contributors.length).toBe(1);
    expect(decodeContributorDesk({ contributors: [row, { ...row, origin: 'partner' }], nextCursor: null })).toBeNull();
    expect(decodeContributorDesk({ contributors: [{ ...row, mine: 'yes' }], nextCursor: null })).toBeNull();
    expect(decodeContributorDesk({ nextCursor: null })).toBeNull();
  });
});
