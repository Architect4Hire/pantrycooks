# Food photographs: provenance

Image files only. Nothing in PantryCooks reads the PantryPress or CreatorPantry repositories at build time or at
runtime.

- **Owner and permission.** The photographs belong to the owner of the Pantry family (PantryCooks, PantryPress and
  CreatorPantry), who allows their reuse across it.
- **Source.** Copied as built from PantryPress (`src/web/projects/pantrypress-admin/public/images/food/`), whose own
  `PROVENANCE.md` traces them to the camera originals of photos 3, 4, 10 and 12 in the CreatorPantry repository. The
  numbers are CreatorPantry's, kept so the sets can be matched.
- **Content.** Food only: no photo shows a person or a real blog.
- **Renditions.** Each is a 2:3 portrait at 640, 1080 and 1600 px wide in AVIF and WebP, plus a 640 px JPEG for a
  browser that takes neither. All metadata, location included, is stripped.
- **Where they are shown.** The account doors' photo pane (`src/app/core/frame/door-photos.ts`): sign in (3), create
  an account (12), a forgotten or reset password (10), and email confirmation (4).

The logo renditions in `../brand/` (`logo-192`, `logo-384`, WebP and PNG) are `docs/images/PCLogo.png`, trimmed to
its drawing and resized.
