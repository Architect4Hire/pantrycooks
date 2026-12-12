# RP.1.11 Print View and Save as PDF Decisions

Decisions taken while making the public recipe page print as a recipe card (RP.1.11, CK-09). They continue the
numbering of [`rp-1-10-recipe-page.md`](rp-1-10-recipe-page.md). The owner approved the print layout before
implementation and chose on one question: the allergen rows print with their caveat, and the diet labels do not
(PC-167). After the review the printed labels also carry the date they were worked out on. That was not in the
approved layout, and it awaits the owner (PC-167).

Date: 2026-12-11.

| ID | Decision | Status |
| --- | --- | --- |
| PC-164 | "Save as PDF" is the browser's print dialog, over one print stylesheet on the recipe page | Decided |
| PC-165 | Paper shows only what the page marks `on-paper` | Decided |
| PC-166 | On paper a library part is its content | Decided |
| PC-167 | The allergen rows print with their caveat and their date; the diets stay on screen | Rows and diets decided by the owner; the date awaits the owner |
| PC-168 | A printed copy names its source: the canonical address, written out in a footer on paper only | Decided |

```text
Web       /recipes/:slug   "Print or save as PDF" (pc-page-head actions) → window.print()
          resolver         RecipePage.ready gains readAt (when Recipes answered), handed on in TransferState
          @media print     body in points · .main > :not(.on-paper) and the rail hidden
                           ingredients in two columns · allergens side by side · .as-of and .source (paper only)
Library   on paper:        pc-page-head  no breadcrumb, picture, tile or actions; title 20pt, lede 11pt
                           pc-card, pc-sheet  no edge, fill, shadow or padding; no margin rule or holes
                           ruled list    outlined dots, numbers in ink, tighter rows, no row split
                           pc-topic-card blocks, heading 13pt and kept with what follows
                           global.scss   @page margin 12.7mm
```

No service, contract or route changed. The change is the recipe page, its resolver, five library parts and the
global stylesheet.

## PC-164 "Save as PDF" is the browser's print dialog

Every browser's print dialog offers PDF as a destination, so the recipe card is one print stylesheet on the page that
already exists, and the PDF is the browser's. There is no separate print route and no PDF made on the server: either
would draw a second copy of the recipe that could drift from the page, and a PDF renderer would be a new dependency
for something every browser already does.

A **"Print or save as PDF"** secondary button in the page head calls `window.print()`. It is drawn on the server, so
nothing moves when the page hydrates (a button that appeared afterwards would push the whole recipe down, which counts
against CLS). With JavaScript off the button does nothing, and the browser's own Print gives exactly the same card;
that trade is recorded under "Known gaps". The button is drawn only for a recipe, never on the not-found or
unavailable page. Only a click calls `print()`, and a click only happens in a browser, so the server never reaches for
`window`.

The PDF's file name is the document title, "{Recipe} · PantryCooks", which RP.1.10 already writes.

## PC-165 Paper shows only what the page marks `on-paper`

The restriction is "no ads, navigation or comments in print". Neither ads (RP.4.7) nor reviews (RP.3.7) exist yet, so
a rule that hid each by name would have to be remembered by two prompts that have not been written. Instead, paper is
an allow-list: in the page's own column (`.main`), only a child marked `on-paper` prints, and the rail never does. Today
that is the facts, the ingredients and method, and the diet and allergen card. A later prompt's ad slot or reviews card
stays off paper unless it adds the class, and a spec fails if anything unmarked in that column prints.

What stays off: the breadcrumb, the print button and the hero picture (the library's, PC-166); the pantry, plan and
list panels; a step's picture; the gallery; and "About this recipe". The consent bar was already off paper.

The card is laid out in points with a 12.7 mm (½ inch) margin, which suits Letter and A4 alike. The margin is
`global.scss`'s, because `@page` is global whatever stylesheet declares it. The paper size is the
reader's choice in the dialog. The design aims at Letter, the shorter of the two sheets:

- the ingredients in two balanced columns, so a long list takes half the height;
- the method in one column;
- a group's heading kept with its first line (`break-after: avoid`);
- no step or line split across sheets (`break-inside: avoid`);
- a card's heading kept with what follows it.

A recipe too long for a sheet runs on to the next: the ingredient columns continue, and no step is cut.

The page reaches into no library part. The first version set the page and card titles in points through
`::ng-deep`. The review found that wider than `DESIGN-SYSTEM.md`'s one sanctioned reach, so the library now sets its
own headings in points on paper (PC-166).

## PC-166 On paper a library part is its content

The page head already printed as its words, leaving its picture and tile off. Four more parts drew things on paper that
only make sense on a screen, so each now has its own print rules, following the same principle.

- **`pc-page-head`** also leaves off its breadcrumb and its actions, and sets its title at 20 pt and its lede at
  11 pt. The screen's fluid title is sized by a window that a printer does not have. A link and a button do nothing on paper. Its print
  block moved to the end of its styles. Before the move, the actions slot's own `display: flex`, later in the same
  sheet, won back on paper and the print button still printed. The first round of print snapshots caught this; the
  specs had not.
- **`pc-card`** has no edge, fill, shadow or padding on paper. A box round each topic spends ink and room.
- **`pc-sheet`** has no outline, fill or shadow, and no margin rule or punched holes, on paper. Printed, they would be
  a picture of paper on paper.
- **The ruled list** draws its dots as outlines and its numbers in the page's ink on paper. A browser leaves
  backgrounds off unless asked, so a filled dot vanished and a number's badge left its digit floating in the tone's
  colour. Rows are closer, the rule is a hairline, and no row splits across sheets.
- **`pc-topic-card`** is laid out as blocks on paper, with its head kept with what follows and its heading at 13 pt.
  A print engine would not keep a grid row's heading with the next row, and "Method" was left alone at the foot of a
  sheet.

A theme printed from dark is already light on paper (`themes.scss`), so none of these knows which theme it came from.

The library specs check each of these by computed style on paper. A test cannot switch to print media, so the specs
flip every `@media print` rule in the document to `all` where it stands, keeping the cascade in its order. The first
version of that helper appended the print rules after everything else, which reordered the cascade and hid the page
head's bug. The page head now has a computed check of its own.

## PC-167 The allergen rows print with their caveat and their date; the diets stay on screen

The owner's choice. The prompt names the title, ingredients, steps and source URL. Leaving the allergens off paper
would drop the one safety-relevant thing on the page from the copy a cook carries into the kitchen. Printing them
without the caveat would read as a guarantee (`.claude/rules/recipes.md`: "not confirmed" is not "free of"). So the
Diet and allergens card prints:

- its caveat sentence, unchanged;
- its three allergen rows ("Contains", "Not confirmed", "Not in the listed ingredients"), side by side so they take a
  line or two.

- a line saying when they were worked out: "Worked out on {date}, when this copy was read. The page always has the
  latest labels."

The date was added after the review, and the owner has not yet ruled on it. Taking it out means removing the
`.as-of` paragraph and its spec; `readAt` on the resolver's page can stay or go with it. The labels are worked out on every read (PC-149), so a printout can outlive a
Catalog answer or a re-parse. Without a date, it would keep saying "Not in the listed ingredients: Milk" with nothing
to show how old that is. The published date would be the wrong date, because the labels change without a new
version. The right date is the read: the resolver records when Recipes answered (`readAt`), and hands it to the
browser in `TransferState` with the recipe, so the server's page and the hydrated one print the same date, and a
reader with JavaScript off gets it too. The date is formatted in UTC and `en-US`, like the published date.

The diet rows and their heading are screen-only. The card's heading still reads "Diet and allergens"; it is the same
card, and its caveat speaks of labels.

## PC-168 A printed copy names its source

A link on paper cannot be followed, so a footer that only appears on paper writes out where the copy came from:
"From PantryCooks · {canonical URL}". It is the same address the page's `<link rel="canonical">` names: the request's
own origin plus `/recipes/{slug}` (PC-159). When syndicated recipes arrive, their canonical URL points at the source,
and the footer follows the canonical link. On screen the footer is `display: none`, so a screen reader does not read
the page's own address back to a visitor who is on it.

## Review

`@design-review` raised one blocker, five warnings and seven suggestions. Changed:

- **The printed allergen labels carry the date of the read** (blocker; PC-167).
- **The library sets its own headings in points on paper.** The page's `::ng-deep` reach is gone.
- **The allergen rows are a wrapping flex row**, not an implicit grid column. Specs measure that the rows share a
  line and that the ingredient lines sit at two left edges.
- **`@page` moved to `global.scss`.**

Declined, with the reason:

- **Printing "From" (Community, Editorial…) in the footer.** The Tested badge is what says a recipe was tested, and
  it prints; a community recipe prints without it.
- **A `<noscript>` line beside the button.** Angular would hydrate the noscript's content as text in a browser with
  JavaScript, and a reader with JavaScript off has the browser's own Print, which needs no instruction.
- **Global `.screen-only` and `.paper-only` classes.** `DESIGN-SYSTEM.md` makes these a feature's own classes, and the
  page contract keeps the global utilities to a short reviewed list. The next feature that prints can make the case.
- **A `columns` input on `pc-sheet`.** Two columns of ingredients is the recipe card's layout choice, not the sheet's.
- **A print preview in the showcase.** The showcase is a screen and cannot show print media. The parts' specs check
  their paper styles, and `DESIGN-SYSTEM.md` says what each does on paper.
- **Regression checks of the kitchen view and recipe sheet.** Neither exists in PantryCooks; `DESIGN-SYSTEM.md`
  mentions them only as CreatorPantry's.

## Known gaps

- **The button does nothing with JavaScript off.** The browser's own Print gives the same card. A button drawn only
  after hydration would avoid this, but it would shift the page and cost CLS.
- **No print options.** There is no toggle for the picture, the servings or the units, as some recipe sites offer.
  Servings (RP.2.1) and units (RP.2.2) do not exist yet. When they do, the printed card should show what the page
  shows, which the stylesheet already does for anything in a marked part.
- **Not checked in Firefox or Safari.** The snapshots are Chromium's. Every rule used (`@page` margin, `columns`,
  `break-*`, the `lh` unit) is supported by both, but nobody has printed from them.
- **Not printed from a live stack.** The snapshots ran against the built SSR host and a stand-in Recipes serving the
  seed recipes in the public read's shape, with no hero picture, which is left off paper anyway. The seed has still
  not been run against a live AppHost (RP.1.10's gap).
