/**
 * The display-ad slots a page draws, as Commerce answers them (MN-01, RP.4.7). The page draws the ones it is given and no
 * others, so the budget is the server's; an empty answer is a deployment with no ads.
 */

/** The pages that carry ads. */
export type AdPage = 'recipe' | 'article';

export interface AdSlot {
  /** Which place in the page it is. */
  readonly key: string;
  /** What the slot frames: the slot's own key and nothing about the page or its reader. */
  readonly frameUrl: string;
}

/** `https`, or a developer's stand-in on this machine: the server's own rule (`AdFrameAddress`), read again here. */
const FRAME = /^(https:\/\/|http:\/\/(localhost|127\.0\.0\.1)[:/])/;

export function decodeAdSlots(value: unknown): readonly AdSlot[] | null {
  const slots = typeof value === 'object' && value !== null ? (value as Record<string, unknown>)['slots'] : null;
  if (!Array.isArray(slots)) return null;

  const decoded: AdSlot[] = [];
  for (const slot of slots) {
    const { key, frameUrl } = (slot ?? {}) as Record<string, unknown>;
    if (typeof key !== 'string' || typeof frameUrl !== 'string' || !FRAME.test(frameUrl)) return null;
    decoded.push({ key, frameUrl });
  }
  return decoded;
}
