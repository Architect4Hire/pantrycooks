# RP.2.3–RP.2.5 Cook Mode, Step Timers and Check-off Decisions

Decisions taken while building cook mode (RP.2.3, CK-03), step timers (RP.2.4, CK-04) and ingredient check-off (RP.2.5,
CK-05), which the owner asked to build together with one round of testing. They continue the numbering of
[`rp-2-2-units.md`](rp-2-2-units.md). The owner approved one combined design — cook mode's layout, timer behaviour per
platform, the check-off interaction — before implementation, and chose the recommendation on three questions: cook mode
is public (PC-239), checks are shared by the recipe page and cook mode (PC-243), and notifications are asked for on the
first timer start (PC-242).

Date: 2026-12-12.

| ID | Decision | Status |
| --- | --- | --- |
| PC-239 | Cook mode is a public flow at `/recipes/{slug}/cook`, full-screen through the frame's `focus` mode | Decided by the owner |
| PC-240 | Every control works without touch; a step change is said once; the screen stays on | Decided |
| PC-241 | Timer behaviour per platform, and the words that say what a platform cannot do | Decided by the owner |
| PC-242 | A timer keeps an end time, kept for the tab; its end is told every way the page can, said once | Decided by the owner |
| PC-243 | Checks are the tab's, per recipe, shared by both pages, never sent | Decided by the owner |
| PC-244 | Three library changes: a timer's length in words, a check row in a ruled list, check rows on paper | Decided |
| PC-245 | A timer belongs to its recipe: leaving the recipe discards its timers | Decided by the owner (after delivery) |

```text
Web    /recipes/:slug/cook?step=&servings=&units=   the recipe page's resolver · data { frame: 'focus', tone: 'tomato' }
       core/cooking/   StepTimers · CheckOff · ScreenWakeLock · CookingPlatform
       shared/cooking/ IngredientChecklistComponent · TimersTrayComponent
       public/cook/    CookModeComponent
       recipe page     "Start cook mode" (primary) · pc-check-row lines · pc-timer-button per timed step · the tray
       frame           data { frame: 'focus' }: no header, footer or skip link; the tone honoured in the public half
       decoder         a step's ingredientLineIds (Recipes already sent them)
Library pc-timer-button `duration` and `announce` · ul[pcRuledList] > li > pc-check-row takes the dot · check row on paper
No service, no route of an API, no event, no migration: cooking is the browser's
```

## PC-239 A public flow, full-screen

Cook mode reads its recipe through the recipe page's own resolver — a recipe that is not public is a 404 here too, and a
retired slug's 301 keeps cook mode and its step — at the count and in the system the recipe page was showing. It is
server-rendered like every public page, `noindex`, with the recipe page as its canonical, and it is one of the six public
pages the page contract judges.

The frame gained a third mode beside a page's width and an account door: `data: { frame: 'focus' }` draws the page
alone, with no header, footer or skip link, in either half, and sets the route's tone on `<main>` in the public half too,
so cook mode is tomato. There are no ads in the public frame yet; cook mode's frame will never host one (RP.4.7 must
honour `focus`).

The recipe page's primary page-head action is "Start cook mode", teal as the design system keeps primary actions.

## PC-240 Without touch, said once, the screen on

- **Keyboard**: ← and → (and PageUp, PageDown) move between steps, Home and End go to the ends, Escape goes back to the
  recipe. Only text entry keeps its keys, so a cook who has just ticked a checkbox still turns the step with the arrows;
  a key a control has handled — Escape closing the "All ingredients" drawer — is not also a move.
- **Swipe**: a finger or a pen moving 50px sideways, more than it moves down; never a mouse selecting the step's text,
  and never a drag that began on a control. Pinch-zoom over the step still works.
- **Said once**: focus moves to the step's heading, which reads "Step 3 of 8". No live region repeats it.
- **The step is in the address** (`?step=3`, replacing the entry), so a reload keeps the cook's place.
- **The screen**: the Screen Wake Lock is asked for after the page loads and again whenever the cook comes back to the
  tab, and released when cook mode closes or the cook turns the switch off. A lock the browser grants after cook mode has
  closed is let go at once. A browser with none says "Your browser can't keep the screen on".
- **Previous and Next stay at the bottom of the screen**, in reach of a wet thumb, however long the step.

## PC-241 Timer behaviour per platform

| Platform | Keeps time | When it ends while the cook is elsewhere | What the page says |
| --- | --- | --- | --- |
| Desktop Chrome, Edge, Firefox (background tab) | yes, by end time | notification if allowed; the alarm can be up to a minute late (background throttling) | nothing |
| Android Chrome (screen off or app switched) | yes | the alarm and notification may wait until the cook is back; cook mode keeps the screen on | "When your screen is off, the alarm may sound only when you come back." |
| iPhone and iPad Safari | yes | no website notifications (only Home Screen apps); a locked page is paused, so the alarm sounds on return | "Safari can't notify you from a website, and it pauses this page while your screen is locked…" |
| Notifications refused or missing anywhere | yes | the page's own alarm only | "Notifications are off, so keep this page open to hear the alarm." |

The words come from feature detection after the page loads, and again after the cook answers the notification prompt;
the server renders none of them.

## PC-242 End times, kept for the tab, said once

A timer keeps an **end time**, never a count, so a throttled or frozen page shows the right time the moment it runs
again. Several run at once; a timer started on the recipe page is still running in cook mode. They are kept in session
storage, restored after the page's first render (so hydration finds the server's page), and a press just after the end
counts as a press on an ended timer.

When one ends, the next time the page runs: a toast that stays until dismissed — the one announcement, so every timer
button on the page leaves its own to it (PC-244) — a short tone (readied on the start press, because a browser plays
sound only for a page the cook has touched), a vibration where there is one, and a system notification if allowed,
asked for the first time a timer is started. A timer that ended while the tab was closed comes back ended, with its toast
and no tone. A scheduled notification that fires with the page asleep would need a service worker; that is not built.

The tray ("Timers") lists every timer with its step, the time left and its controls, above the recipe page's method and
under cook mode's bar. Every timer in it is the recipe on screen's (PC-245).

## PC-245 A timer belongs to its recipe

The owner's rule, set after delivery: navigating away from a recipe resets its timers, so they do not show on other
recipes. Moving between a recipe's page and its cook mode — `/recipes/{slug}` and `/recipes/{slug}/cook`, whatever the
step, count or system in the query — keeps them, because that is how a recipe is cooked. Any other page, another recipe
included, discards that recipe's timers and their toasts as the navigation ends, and a tab reloaded on another page
restores none of them. The tray therefore no longer names another recipe's timers, which the approved design allowed.

## PC-243 Checks are the tab's

Each ingredient line is a `pc-check-row`, on the recipe page, beside cook mode's step and in its drawer. The checks are
kept per recipe in session storage, shared by both pages, restored after render, and never sent anywhere. A check is the
line's id, so it survives a change of count or system. A write merges with what the tab holds even when the page has not
read it yet, and a recipe reached by an in-app link reads its own checks. "Clear checks" shows once a line is ticked. On
paper the boxes are left off and nothing is struck through.

## PC-244 Library changes

- `pc-timer-button` gains `duration`, a length in the consumer's words ("Start 1 min 30 sec timer") for a timer that is
  not whole minutes, and `announce`, which a page turns off where the end is announced once elsewhere.
- A `pc-check-row` in a `ul[pcRuledList]` row draws its box in the row's dot's place; on paper the dot comes back.
- A `pc-check-row` prints as its words: no box, nothing struck through.

Each is in the showcase, `DESIGN-SYSTEM.md` and `.claude/rules/design-system.md`.

## What the implementation differs from, and what it leaves

- **No live region for a step change** — the design said "announced once"; focus on the heading does it, and a second
  channel repeated it (the review).
- **The progress bar reads "Through the method"**, beside the heading's "Step 3 of 8", after the phone check showed the
  count three times.
- **A `?step=` change while cook mode is open is not followed**; nothing links to a step yet.
- **PageUp and PageDown turn steps**, so a long step is not paged by them; it scrolls with Space or the scroll bar.
- **No background alarm with the page asleep** (PC-242), and **no saved preference** for the wake lock.
- **No ads assertion**: there is no ad slot to assert against until RP.4.7.

## Review

`@design-review` and `@test-gap-analyzer` ran after the one round of testing. **Fixed, each with a spec, the main three
shown to fail without their fix:** Escape in the drawer also leaving cook mode; checks lost on an in-app move between
recipes (and a write over checks not yet read); a wake lock granted after closing leaking; two hydration mismatches (the
wake-lock switch and restored timers read before the first render); a timer's end announced up to three times; a step
change said twice; a mouse drag or a drag from a control turning the step; the arrows dead after ticking a checkbox; a
pause just after the end storing "0:00 left"; the notification words stale after the prompt; pinch-zoom blocked over the
step. **Added:** the showcase example of check rows in a ruled list. **Recorded above:** `?step=` while open, PageUp and
PageDown, the asleep-page alarm, no ads assertion.

## Verification

- Web: `npm run build` (library, signed-in bundle, SSR) is clean; `npm test` passes — the page contract (6 public pages,
  0 new exemptions), **624 library specs** (up from 622) and **349 app specs** (up from 310). Prettier passes on every file
  touched.
- Specs cover two timers at once, a frozen page catching up, pause and resume, a reload restoring timers, the
  notification asked once and refreshed, the wake lock taken, retaken, refused, missing and let go late, keyboard use in
  every key and inside the drawer and a checkbox, swipe and its refusals, the step in the address, the step's own lines,
  the shared checks, the frame's focus mode, and the head.
- **The built SSR host behind a stand-in Recipes, in a browser** at 390px and 1440px, light and dark: cook mode's steps by
  keyboard with focus on the heading and `?step=` following, a 90-second timer running in the tray and surviving a
  reload, the "Notifications are off" sentence where the browser refused them, the sticky Previous / Next, the recipe
  page's check rows (ticked by their label and kept in the tab) and "Start cook mode".
- **Not run**: the live AppHost, Lighthouse, and a screen reader.
