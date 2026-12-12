/**
 * The account doors — signing in, signing up, a forgotten or reset password, an address confirmed — and the food
 * photograph each one shows beside its form (`data: { door }` on the route). The photographs belong to the owner of
 * the Pantry family and are shared with PantryPress (`public/images/food/PROVENANCE.md`). Each is a 2:3 portrait,
 * built at three widths in AVIF and WebP and once as a JPEG for a browser that takes neither. No photo shows a person.
 */
export type AccountDoor = 'sign-in' | 'sign-up' | 'password' | 'confirm';

export const ACCOUNT_DOORS: readonly AccountDoor[] = ['sign-in', 'sign-up', 'password', 'confirm'];

/** One photograph's renditions, ready for a `<picture>`. URLs are relative, so they resolve under `/app/`. */
export interface DoorPhoto {
  readonly id: number;
  readonly avif: string;
  readonly webp: string;
  readonly jpeg: string;
  readonly width: number;
  readonly height: number;
}

const PHOTO_OF: Readonly<Record<AccountDoor, number>> = {
  'sign-in': 3,
  'sign-up': 12,
  password: 10,
  confirm: 4,
};

/** The widths built, smallest first. */
const WIDTHS = [640, 1080, 1600] as const;

/** The JPEG's width, and the intrinsic size the `<img>` declares so the pane reserves its space. */
const FALLBACK_WIDTH = 640;

function srcset(id: number, format: 'avif' | 'webp'): string {
  return WIDTHS.map((width) => `images/food/photo-${id}-${width}.${format} ${width}w`).join(', ');
}

export function doorPhoto(door: AccountDoor): DoorPhoto {
  const id = PHOTO_OF[door];
  return {
    id,
    avif: srcset(id, 'avif'),
    webp: srcset(id, 'webp'),
    jpeg: `images/food/photo-${id}-${FALLBACK_WIDTH}.jpg`,
    width: FALLBACK_WIDTH,
    height: (FALLBACK_WIDTH * 3) / 2,
  };
}
