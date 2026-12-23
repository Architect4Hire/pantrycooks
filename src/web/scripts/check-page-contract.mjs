// Fails when a page drifts from the page contract.
//
// `@pantry-cooks/ui` owns the parts every page is built from, the page head owns the one `h1`, and the site frame
// (`core/frame/`) owns the one gutter, the width and the tone (DESIGN-SYSTEM.md, "Composing a page").
// A page that pads its own host, prints its own header, or redraws a grid of cards, a facts list, a toolbar field,
// a step list, a chip, a sliding panel, a pantry status or any other part the library draws is how a design
// system comes apart one stylesheet at a time. Karma runs in a browser and cannot read a stylesheet from disk, so
// this is a script `npm test` runs first rather than a spec. Ported from CreatorPantry's, with its rules and
// PantryCooks' own parts (`kitchen-part`).
//
// Three scopes.
// - Signed-in pages: every `loadComponent` and `loadChildren` reachable from `app.routes.app.ts`. The `frame` and
//   `page-head` rules judge them; the site frame frames them, so they may not frame themselves.
// - Public pages: everything under `src/app/public/`, server-rendered and outside any shell. They answer to every
//   part rule, and to three of their own: one headline per routed page (an `h1`, or the `pc-page-head` that prints
//   one); one gutter and three widths, all tokens; and controls from the library.
// - Every other template and stylesheet under `src/app` answers to the part rules, because a part redrawn in a
//   child component is still redrawn.
// The showcase is not judged: it draws every part, in every tone, on purpose.
//
// A rule is never loosened to let a file through. Fix the file, or list it in EXEMPTIONS with the reason; an
// exemption that no longer matches anything fails too, so the list cannot outlive what it excuses.

import { existsSync, readdirSync, readFileSync } from 'node:fs';
import { dirname, join, relative, resolve } from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';

const root = resolve(dirname(fileURLToPath(import.meta.url)), '..');
const appDir = resolve(root, 'src/app');
const publicRoutes = resolve(appDir, 'app.routes.ts');
const signedInRoutes = resolve(appDir, 'app.routes.app.ts');
/** Not judged: the design-system showcase draws every part, in every tone, on purpose. */
const OUTSIDE = /[\\/]showcase[\\/]/;
/** The public pages: server-rendered, outside any shell, and judged by their own shape. */
const PUBLIC_PAGE = /[\\/]src[\\/]app[\\/]public[\\/]/;

/** What each rule protects, printed once under its failures. */
export const RULES = {
  frame:
    "The shell's page frame owns the gutter and the width. Remove the declaration; a page that needs another width asks with `data: { pageWidth: 'reading' | 'wide' }` on its route.",
  'one-h1':
    '`pc-page-head` prints the one `h1` on a page. Give the page a `pc-page-head` and start everything else at `h2`.',
  'page-head':
    'A routed page opens with `pc-page-head` (and `a[pcBackLink]` for its breadcrumb); it draws no header of its own.',
  'card-grid':
    'A list of cards is `ul[pcCardGrid]`; short fields in a line are `pc-field-row`; term-and-value pairs are `dl[pcFacts]`.',
  facts: 'Term-and-value pairs are `dl[pcFacts]` of `div[pcFact]`, `stacked` or `inline`.',
  'toolbar-field':
    'A toolbar\'s search box is the feature\'s own `<input type="search">` inside `pc-search-field` (inside `pc-field` where it has a visible label); a toolbar filter or sort is a `<select>` inside `pc-select-field`.',
  board:
    'Columns of ordered things are `pc-board-column` inside `[pcBoard]`; the feature supplies the list in each and how a thing moves.',
  stepper: 'The steps of a flow are `pc-stepper`.',
  'filter-panel':
    'A library\'s filters beside its results are `pc-filter-panel`, each filter a `pc-filter-group`; a feature draws no filters column, sidebar or disclosure of its own (DESIGN-SYSTEM.md, "A filters panel").',
  chip: 'A filter with a few fixed answers is `button[pcChip]` in a `[pcChipGroup]`.',
  'ruled-list':
    'A list read down the page, a rule under each row, is `ul[pcRuledList]` or `ol[pcRuledList]` (numbered), on a `pc-sheet` where it sits like paper; a feature draws no ruled rows, numbers or paper of its own (DESIGN-SYSTEM.md, "A sheet to read down").',
  'stat-tile':
    'A figure read at a glance is `pc-stat-tile`: the count and what it counts as one sentence, a line of context and a link (DESIGN-SYSTEM.md, "Meters and figures").',
  'option-card':
    'One choice among several, compared side by side, is `pc-option-card` in a `ul[pcCardGrid]`: its key facts as tags, the rest behind its disclosure, and its one button. A value a Save submits is `pc-choice-group` (DESIGN-SYSTEM.md, "Choosing between options").',
  drawer:
    'A panel over the page is `pc-drawer` (or `pc-dialog`), and a picture shown large is `pc-lightbox`; a feature positions nothing against the viewport.',
  illustration:
    "A drawing for an empty state or a card with no picture is `pc-illustration` (or `pc-empty-state`'s `illustration`), one of the drawn set, and the panel a card without a picture takes is `pc-media-card`'s (`illustration` or `glyph`); a feature draws neither of its own.",
  generated:
    'What a model made is marked by `pc-generated-label` (or `pc-generated` around it), whose `kind` picks the words — "Drafted by AI", "Made by AI", "Read by AI"; a feature writes no label of its own (DESIGN-SYSTEM.md, "Generated content").',
  skeleton:
    "Loading draws `pc-skeleton` (`line`, `block`, `circle`, `card`), which draws the shape of what is coming, or `pc-list-shell`'s `loadingLayout`; a feature draws no placeholder or shimmer of its own.",
  spinner:
    'Something on its way spins with `pc-spinner` — the one a busy `pcButton` and a busy `pc-status-pill` draw; a loading region draws `pc-skeleton`, not a spinner, and a feature draws no spinner, loader or rotating keyframe of its own (DESIGN-SYSTEM.md, "Loading holds the space of what is coming").',
  loading:
    'Something on its way holds the space it will take, drawn as its shape (`pc-skeleton`, or `pc-list-shell`\'s `loadingLayout`), and is said once, in a visually hidden status that is always present (`.pc-sr-only`, role="status"). No visible "Loading…", "Reading your…" or "Checking…" sentence stands in for it. A pager button may say "Loading more…"; a button reporting what the cook just pressed keeps its own words.',
  'button-busy':
    'A button whose action is in flight takes `pc-button`\'s `busy`, which sets `aria-busy` and draws the spinner; its words ("Saving…") and whether it is `disabled` or `aria-disabled` while it waits stay the feature\'s. A template binds no `aria-busy` on a `pcButton` of its own, and a `pcButton` whose words turn to "…" while it waits binds `[busy]` to the same condition (DESIGN-SYSTEM.md, "A button that is waiting").',
  enter:
    "Content arriving fades and rises once, by the library's `pcEnter` — a list shell's ready content, a generated result, a group of options (DESIGN-SYSTEM.md, \"Content arrives once, gently\"). The entrance tokens, the `pc-enter` keyframes and `data-pc-enter` are the directive's: carry `[pcEnter]` rather than rebuilding them. Motion about something else — a tab panel's switch, a switch's thumb — is not this rule's.",
  tone: 'An area\'s tone (Pantry basil, Shopping list and grocery orange, Meal plan amber, Cook mode tomato) is set by its route, `data: { tone }`, on the shell\'s page frame. A feature reads `--pc-tone`, `--pc-tone-soft`, `--pc-tone-text` and `--pc-tone-on`; it never sets `data-pc-tone` or declares one of them (DESIGN-SYSTEM.md, "Warmth inside the app").',
  utilities:
    '`.pc-muted`, `.pc-actions` and `.pc-disclosure` live in global.scss. Use the class; do not redeclare it or keep a private `.muted` or `.actions` beside it.',
  'public-h1':
    'A routed public page has one `h1`, in its own template — an `<h1>`, or the `pc-page-head` that prints one. Every section and child component starts at `h2`.',
  'public-frame':
    "A public page frames each section from the public tokens: width `--pc-public-width`, `-narrow` or `-wide` (or `--pc-measure-prose`), gutter `--pc-public-gutter`. A section's `:host` sets no padding, margin or width, and a measure inside a section is a token, never a literal length. Only the hero sizes its own parts.",
  'public-image':
    "A picture on a public page binds `alt`, `width` and `height` (`alt`, `[alt]` or `[attr.alt]`, and the same for each), so the page reserves its space before the picture arrives (CLS) and a screen reader and a crawler get the uploader's words — or an empty `alt` where there are none, never words made up from the recipe (`.claude/rules/seo-ssr.md`, `media.md`).",
  'public-control':
    "A button on a public page is `pcButton` (`<button pcButton>` or `<a pcButton>`), or `button[pcChip]` for a filter, so its size, focus and states are the library's.",
  'affiliate-link':
    'A link the site is paid for is `pc-affiliate-links` (`src/app/shared/affiliate-links/`), which draws the disclosure in the same card as the links and is the only template that may: a feature writes no `rel="sponsored"` and no "Affiliate link" label of its own (GR-09, `.claude/rules/community.md`, "Sponsored and affiliate").',
  'ad-slot':
    'A display ad is `pc-ad-slot` (`src/app/shared/ad-slot/`), the only template with an `<iframe>` in it, and it goes in two places: straight into the recipe page and the article page, at most two to a page, inside no card, sheet, list or rail — so never among ingredients or steps, in cook mode or in the signed-in app (MN-01, `.claude/rules/commerce.md`, "Ads").',
  badge:
    'A tag or a badge — "Gluten-free", "Weeknight", the test kitchen\'s "Tested" — is `pc-badge` (`tone="basil"` with `pc-icon name="check"` for Tested); a feature draws no tag of its own.',
  'kitchen-part':
    "PantryCooks' own parts are the library's: a line's pantry match is `pc-pantry-status`, a recipe's is `pc-pantry-match` (the page's banner) or `pc-match-bar` (a card's); a choice of two to four is `pc-segmented`; an on/off setting `pc-switch`; servings `pc-servings-stepper`; a step's timer `pc-timer-button`; stars `pc-rating`; an active filter `pc-token-chip`; a line to tick off `pc-check-row`, in a `pc-aisle-group` on a list; a plan's day `pc-plan-day`; a header count `pc-count-badge`; a person `pc-avatar`; a recipe in a grid `pc-recipe-card`. A feature draws none of them, and reads `--pc-status-*` only through them (`.claude/rules/design-system.md`).",
};

/**
 * Every file excused from a rule, and why. `file` is relative to `src/web`, with forward slashes.
 * Granting one costs a line here that a reviewer reads.
 */
export const EXEMPTIONS = [
  {
    file: 'src/app/core/frame/site-frame.component.html',
    rule: 'tone',
    reason:
      "The site frame is the shell's page frame: the one place a route's `data: { tone }` becomes `data-pc-tone`, which is what this rule sends every feature to.",
  },
];

const FRAME_PROPERTIES =
  /(?:^|[;{\s])((?:padding|margin)(?:-[a-z-]+)?|max-width|width|inline-size|max-inline-size)\s*:/g;

/** Class names a feature stylesheet may not style, by the rule that owns them. */
const OWNED_CLASSES = {
  'page-head': [
    'page-head',
    'page-header',
    'page-title',
    'back',
    'breadcrumb',
    'page-icon',
    'head-icon',
    'title-icon',
    'head-media',
    'page-media',
    'title-media',
    'masthead',
    'title-row',
    'head-picture',
    'hero-image',
  ],
  'card-grid': ['grid', 'card-grid', 'cards'],
  facts: ['facts', 'fact'],
  'toolbar-field': ['search-field', 'select-field'],
  board: ['board', 'board-column', 'lane', 'lanes', 'kanban'],
  stepper: ['step-list', 'steps', 'stepper'],
  'filter-panel': [
    'filters',
    'filter-panel',
    'filters-panel',
    'filter-group',
    'filter-groups',
    'filter-column',
    'sidebar',
    'search-grid',
  ],
  chip: ['chip', 'chips', 'pill', 'pills'],
  'ruled-list': ['ruled', 'ruled-list', 'ruled-rows', 'notepad', 'ingredient-lines', 'method-steps'],
  'stat-tile': ['stat', 'stats', 'stat-tile', 'stat-tiles', 'kpi', 'kpis', 'figure-tile', 'figure-tiles'],
  'option-card': ['option-card', 'option-cards', 'concept-card', 'concept-title', 'concept-dietary', 'variant-card'],
  illustration: [
    'illustration',
    'illustrations',
    'empty-art',
    'empty-illustration',
    'spot-art',
    'no-picture',
    'picture-panel',
    'picture-placeholder',
  ],
  utilities: ['pc-muted', 'pc-actions', 'pc-disclosure', 'muted', 'actions'],
  badge: ['tag', 'tags', 'tag-row', 'badge-tested', 'verified'],
  'kitchen-part': [
    'pantry-status',
    'status-chip',
    'pantry-match',
    'match-bar',
    'segmented',
    'switch',
    'switch-panel',
    'servings-stepper',
    'timer-btn',
    'timer-button',
    'stars',
    'rating',
    'token',
    'token-chip',
    'check-row',
    'list-item',
    'ingredient',
    'aisle',
    'aisle-group',
    'plan-day',
    'plan__day',
    'count-badge',
    'avatar',
    'recipe-card',
  ],
};

const lineAt = (text, index) => text.slice(0, index).split('\n').length;
const blank = (text) => text.replace(/[^\n]/g, ' ');

/** Where the string opened at `at` ends, just past its closing quote (or the line, if it never closes). */
const stringEnd = (text, at) => {
  let end = at + 1;
  while (end < text.length && text[end] !== text[at] && text[end] !== '\n') end += text[end] === '\\' ? 2 : 1;
  return Math.min(end + 1, text.length);
};

/**
 * Comments become blank space of the same shape, so every later index still names the right line. SCSS adds
 * `//` line comments to CSS's block comments; a `//` inside a string or an unquoted `url(...)` is not one.
 */
function blankComments(css) {
  let out = '';
  for (let at = 0, end; at < css.length; at = end) {
    if (css.startsWith('/*', at)) {
      end = css.indexOf('*/', at + 2);
      end = end < 0 ? css.length : end + 2;
      out += blank(css.slice(at, end));
      continue;
    }
    if (css.startsWith('//', at)) {
      end = css.indexOf('\n', at);
      if (end < 0) end = css.length;
      out += blank(css.slice(at, end));
      continue;
    }
    if (css[at] === '"' || css[at] === "'") end = stringEnd(css, at);
    else if (/^url\(\s*[^\s'")]/i.test(css.slice(at, at + 64))) {
      end = css.indexOf(')', at);
      end = end < 0 ? css.length : end + 1;
    } else end = at + 1;
    out += css.slice(at, end);
  }
  return out;
}

/** A selector list split on its own commas, not those inside `:is(...)` or `:not(...)`. */
function selectorList(list) {
  const parts = [];
  let depth = 0;
  let start = 0;
  for (let at = 0; at < list.length; at++) {
    if (list[at] === '(') depth++;
    else if (list[at] === ')') depth--;
    else if (list[at] === ',' && depth === 0) {
      parts.push(list.slice(start, at).trim());
      start = at + 1;
    }
  }
  parts.push(list.slice(start).trim());
  return parts;
}

/** A nested selector written out against its parent, as Sass does: `&` is the parent, and no `&` is a descendant. */
function nestedSelector(parent, own) {
  if (parent === null) return own;
  const parents = selectorList(parent);
  return selectorList(own)
    .flatMap((child) => parents.map((p) => (child.includes('&') ? child.replaceAll('&', p) : `${p} ${child}`)))
    .join(', ');
}

/**
 * Each rule of a stylesheet: its full selector list, its own declarations, and the line it starts on. A nested
 * rule is reported under the selector Sass would write for it, and is blanked out of its parent's declarations;
 * an at-rule nested in a rule (`@media` inside `:host`) is transparent, so what it declares is the rule's own.
 */
export function cssRules(css) {
  const text = blankComments(css);
  const rules = [];
  const open = [];
  const own = (frame, to) => {
    let body = text.slice(frame.bodyAt, to);
    for (const [from, until] of frame.blanks) {
      const a = from - frame.bodyAt;
      const b = until - frame.bodyAt;
      body = body.slice(0, a) + blank(body.slice(a, b)) + body.slice(b);
    }
    return body;
  };
  let start = 0;
  for (let at = 0; at < text.length; at++) {
    const c = text[at];
    if (c === '"' || c === "'") {
      at = stringEnd(text, at) - 1;
    } else if (c === '#' && text[at + 1] === '{') {
      // Interpolation, `#{$name}`: part of a selector or value, not a block.
      const end = text.indexOf('}', at);
      at = end < 0 ? text.length : end;
    } else if (c === ';') {
      start = at + 1;
    } else if (c === '{') {
      const prelude = text.slice(start, at);
      const lead = prelude.length - prelude.trimStart().length;
      const parent = open.at(-1) ?? null;
      const inherited = parent ? parent.selector : null;
      const atRule = prelude.trimStart().startsWith('@');
      open.push({
        atRule,
        name: prelude.trim(),
        selector: atRule ? inherited : nestedSelector(inherited, prelude.trim()),
        start,
        bodyAt: at + 1,
        line: lineAt(text, start + lead),
        blanks: [],
      });
      start = at + 1;
    } else if (c === '}') {
      start = at + 1;
      const frame = open.pop();
      if (!frame) continue;
      const parent = open.at(-1);
      if (frame.atRule && frame.selector !== null && parent) {
        // Transparent: only the at-rule's own prelude and braces, and the rules inside it, leave the parent.
        parent.blanks.push([frame.start, frame.bodyAt], [at, at + 1], ...frame.blanks);
        continue;
      }
      const body = own(frame, at);
      if (!frame.atRule || body.trim() !== '') {
        rules.push({
          selector: frame.atRule ? frame.name : frame.selector,
          body,
          line: frame.line,
          bodyAt: frame.bodyAt,
          text,
        });
      }
      parent?.blanks.push([frame.start, at + 1]);
    }
  }
  // A rule closes after the rules nested in it; report them in the order they are written.
  return rules.sort((a, b) => a.bodyAt - b.bodyAt);
}

/** `frame`: declarations a routed page makes on `:host` itself — `:host`, `:host(...)`, or either in a list. */
export function frameViolations(css) {
  const found = [];
  for (const rule of cssRules(css)) {
    const targetsHost = rule.selector.split(',').some((selector) => /^:host(\([^)]*\))?$/.test(selector.trim()));
    if (!targetsHost) continue;
    for (const declaration of rule.body.matchAll(FRAME_PROPERTIES)) {
      found.push({
        rule: 'frame',
        line: lineAt(rule.text, rule.bodyAt + declaration.index + declaration[0].indexOf(declaration[1])),
        what: `:host sets ${declaration[1]}`,
      });
    }
  }
  return found;
}

/**
 * `enter`: the entrance belongs to `pcEnter` — the three entrance tokens, the `pc-enter` keyframes it
 * animates, and the `data-pc-enter` it marks an arriving element with. Read over the whole sheet rather than
 * rule by rule, because a `@keyframes` block's own name is not an innermost rule. It does not claim every
 * fade-and-rise: a tab panel's switch and the public hero's collage are motion about something else.
 */
const ENTRANCE = /--pc-(?:duration-enter|enter-distance|enter-stagger)|data-pc-enter|pc-enter(?![\w-])/g;

/** Everything a feature stylesheet redraws that the library or the shell owns. */
export function stylesheetViolations(css) {
  const found = [];
  const sheet = blankComments(css);
  for (const m of sheet.matchAll(ENTRANCE)) {
    found.push({ rule: 'enter', line: lineAt(sheet, m.index), what: `animates an entrance of its own with ${m[0]}` });
  }
  for (const rule of cssRules(css)) {
    for (const [id, names] of Object.entries(OWNED_CLASSES)) {
      for (const name of names) {
        if (new RegExp(`\\.${name}(?![\\w-])`).test(rule.selector))
          found.push({ rule: id, line: rule.line, what: `styles .${name}` });
      }
    }
    if (/\[type=["']?search["']?\]/.test(rule.selector))
      found.push({ rule: 'toolbar-field', line: rule.line, what: 'styles input[type=search]' });
    // The head lays out what is projected into it; a feature that styles its own [pcPageHead…] slot redraws the head.
    for (const m of rule.selector.matchAll(/\[(pcPageHead\w+)\]/g))
      found.push({ rule: 'page-head', line: rule.line, what: `styles [${m[1]}]` });
    const at = (index) => lineAt(rule.text, rule.bodyAt + index);
    for (const m of rule.body.matchAll(/repeat\(\s*auto-(?:fill|fit)/g))
      found.push({ rule: 'card-grid', line: at(m.index), what: 'lays out an auto-filling grid' });
    for (const m of rule.body.matchAll(/position\s*:\s*fixed/g))
      found.push({ rule: 'drawer', line: at(m.index), what: 'sets position: fixed' });
    for (const m of rule.body.matchAll(/translateX\(/g))
      found.push({ rule: 'drawer', line: at(m.index), what: 'slides with translateX' });
    // `skeleton`: a placeholder of a feature's own, by its name (`.skeleton`, `.skeleton-row`, `.shimmer`), by the
    // library's skeleton tokens or sweep, or by a keyframe that moves a background — a shimmer whatever it is called.
    for (const m of rule.selector.matchAll(/\.((?:skeleton|shimmer)[\w-]*)/g))
      found.push({ rule: 'skeleton', line: rule.line, what: `styles .${m[1]}` });
    for (const m of rule.body.matchAll(/--pc-skeleton-[\w-]+|pc-skeleton-sweep/g))
      found.push({ rule: 'skeleton', line: at(m.index), what: `draws with ${m[0]}` });
    if (
      /^(from|to|[\d.]+%)(\s*,\s*(from|to|[\d.]+%))*$/.test(rule.selector) &&
      /background-position\s*:/.test(rule.body)
    ) {
      found.push({ rule: 'skeleton', line: rule.line, what: 'animates a background-position shimmer' });
    }
    // `spinner`: one of a feature's own, by its name (`.spinner`, `.loading-spinner`, `.loader`, `.spin`) or by a keyframe that turns
    // something — a spinner whatever it is called.
    for (const m of rule.selector.matchAll(/\.([\w-]*spinner[\w-]*|loader[\w-]*|spin)(?![\w-])/g))
      found.push({ rule: 'spinner', line: rule.line, what: `styles .${m[1]}` });
    if (
      /^(from|to|[\d.]+%)(\s*,\s*(from|to|[\d.]+%))*$/.test(rule.selector) &&
      /(?:^|[;{\s])rotate\s*:|rotate\(/.test(rule.body)
    ) {
      found.push({ rule: 'spinner', line: rule.line, what: 'animates a rotation' });
    }
    // `tone`: the route owns a tool's tone. A part reads --pc-tone*; a feature never sets it.
    if (/\[data-pc-tone/.test(rule.selector))
      found.push({ rule: 'tone', line: rule.line, what: 'selects on [data-pc-tone]' });
    for (const m of rule.body.matchAll(/(--pc-tone[\w-]*)\s*:/g))
      found.push({ rule: 'tone', line: at(m.index), what: `declares ${m[1]}` });
    // The panel tokens are pc-media-card's: a feature reading them is drawing a no-picture panel of its own.
    for (const m of rule.body.matchAll(/var\(\s*--pc-tone-panel/g))
      found.push({ rule: 'illustration', line: at(m.index), what: 'draws a no-picture panel from --pc-tone-panel' });
  }
  return found;
}

/** The one component that draws a paid link, and so the one template `affiliate-link` does not judge. */
const AFFILIATE_PART = /[\\/]src[\\/]app[\\/]shared[\\/]affiliate-links[\\/]/;

/**
 * `affiliate-link`: a paid link drawn anywhere but the part that discloses it — by its `rel`, static or bound, or by a
 * label of its own. A sentence that mentions affiliate links is prose; a label is an element that starts with the words.
 */
export function affiliateViolations(html) {
  const markup = html.replace(/<!--[\s\S]*?-->/g, (comment) => comment.replace(/[^\n]/g, ' '));
  return [
    ...[...markup.matchAll(/\brel\]?=(?:"[^"]*\bsponsored\b|'[^']*\bsponsored\b)/g)].map((m) => ({
      rule: 'affiliate-link',
      line: lineAt(markup, m.index),
      what: 'draws a sponsored link of its own',
    })),
    ...[...markup.matchAll(/>\s*Affiliate link(?=\s*[<,·:(])/g)].map((m) => ({
      rule: 'affiliate-link',
      line: lineAt(markup, m.index),
      what: 'writes its own "Affiliate link" label',
    })),
  ];
}

/** The one component that draws an ad, and the two pages that may place it. */
const AD_PART = /[\\/]src[\\/]app[\\/]shared[\\/]ad-slot[\\/]/;
const AD_PAGE = /[\\/]public[\\/](?:recipe[\\/]recipe-page|article[\\/]article-page)\.component\.html$/;
/** The most ads one page may carry: Commerce's own budget (`AdSlots.MaxPerPage`). */
const MOST_ADS = 2;

/** Whether a position in a template is inside an `@for`, whose one ad would be as many as it has turns. */
function repeated(markup, index) {
  const blocks = [];
  const plain = markup
    .slice(0, index)
    .replace(/\{\{[\s\S]*?\}\}/g, '')
    .replace(/="[^"]*"/g, '');
  for (const m of plain.matchAll(/@(\w+)[^{}]*\{|\}/g)) {
    if (m[1]) blocks.push(m[1]);
    else blocks.pop();
  }
  return blocks.includes('for');
}

/** `ad-slot`: a frame of a feature's own, or an ad where one may not be. `mayPlace` marks the two pages that carry them. */
export function adViolations(html, { mayPlace = false } = {}) {
  const markup = html.replace(/<!--[\s\S]*?-->/g, (comment) => comment.replace(/[^\n]/g, ' '));
  const found = [...markup.matchAll(/<iframe\b/g)].map((m) => ({
    rule: 'ad-slot',
    line: lineAt(markup, m.index),
    what: 'frames a document of its own',
  }));
  [...markup.matchAll(/<pc-ad-slot\b/g)].forEach((m, at) => {
    // Named, not listed by what is refused: whatever a wrapper is called, an ad inside one is inside something.
    const around = enclosingElements(markup, m.index).find(
      (e) => e.tag !== 'article' && !(e.tag === 'div' && /\bclass="(?:layout|main)"/.test(e.attributes)),
    );
    const what = !mayPlace
      ? 'carries an ad on a page that may have none'
      : around
        ? `puts an ad inside <${around.tag}>`
        : repeated(markup, m.index)
          ? 'repeats an ad in an @for'
          : at >= MOST_ADS
            ? `carries more than ${MOST_ADS} ads`
            : null;
    if (what) found.push({ rule: 'ad-slot', line: lineAt(markup, m.index), what });
  });
  return found;
}

/** What any template under the shell may not hold. */
/** A feature's own folder, where a template draws no picture of its own. */
const FEATURE = /[\\/]src[\\/]app[\\/]features[\\/]/;

/**
 * `illustration`, for a feature's template: an inline `<svg>` is a drawing the feature made for itself, which is
 * `pc-illustration`'s to draw. Comments are left out; a picture of the cook's is an `<img>`, not this.
 */
export function featureTemplateViolations(html) {
  const markup = html.replace(/<!--[\s\S]*?-->/g, (comment) => comment.replace(/[^\n]/g, ' '));
  return [...markup.matchAll(/<svg[\s>]/g)].map((m) => ({
    rule: 'illustration',
    line: lineAt(markup, m.index),
    what: 'draws an inline <svg>',
  }));
}

export function templateViolations(html) {
  const found = [];
  const markup = html.replace(/<!--[\s\S]*?-->/g, (comment) => comment.replace(/[^\n]/g, ' '));
  for (const m of markup.matchAll(/<h1[\s>]/g))
    found.push({ rule: 'one-h1', line: lineAt(markup, m.index), what: 'renders an <h1>' });
  for (const m of markup.matchAll(/data-pc-tone/g))
    found.push({ rule: 'tone', line: lineAt(markup, m.index), what: 'sets data-pc-tone' });
  for (const m of markup.matchAll(/data-pc-enter/g))
    found.push({ rule: 'enter', line: lineAt(markup, m.index), what: 'sets data-pc-enter' });
  for (const m of markup.matchAll(/\[style\.(--pc-tone[\w-]*)|(--pc-tone[\w-]*)\s*:/g)) {
    found.push({ rule: 'tone', line: lineAt(markup, m.index), what: `declares ${m[1] ?? m[2]} in a style` });
  }
  for (const m of markup.matchAll(/type=["']search["']/g)) {
    // A search with a visible label and a hint is a form field, and `pc-field` draws that; the toolbar's
    // search has neither and is `pc-search-field`. What neither excuses is a search box no library part drew.
    const before = markup.slice(0, m.index);
    const inside = (tag) => before.lastIndexOf(`<${tag}`) > before.lastIndexOf(`</${tag}>`);
    if (!inside('pc-search-field') && !inside('pc-field')) {
      found.push({
        rule: 'toolbar-field',
        line: lineAt(markup, m.index),
        what: 'has a search input outside pc-search-field and pc-field',
      });
    }
  }
  // `generated`: an element whose whole text is a label for generated output is a hand-drawn label.
  // A sentence that mentions one is prose, and a record's kind bound from code ({{ kindLabel() }}) is not text here.
  for (const m of markup.matchAll(GENERATED_LABEL)) {
    found.push({ rule: 'generated', line: lineAt(markup, m.index), what: `writes its own "${m[1]}" label` });
  }
  // `button-busy`: a pcButton says its action is in flight through `busy`, so `aria-busy` written on one —
  // bound or static — is the hand-rolled copy it replaced. Quoted values are skipped whole, because a binding
  // such as `count() > 0` holds the `>` that would otherwise end the tag.
  for (const m of markup.matchAll(/<(?:button|a)\b(?:[^>"']|"[^"]*"|'[^']*')*>/g)) {
    if (/\spcButton(?=[\s>=/])/.test(m[0]) && /(?:\[attr\.|\s)aria-busy(?=[\s=\]>])/.test(m[0])) {
      found.push({ rule: 'button-busy', line: lineAt(markup, m.index), what: 'sets aria-busy on a pcButton itself' });
    }
  }
  // …and a pcButton that says it is busy in words — `{{ saving() ? 'Saving…' : 'Save' }}` — draws the spinner too.
  for (const m of markup.matchAll(/<(button|a)\b((?:[^>"']|"[^"]*"|'[^']*')*)>([\s\S]*?)<\/\1>/g)) {
    if (!/\spcButton(?=[\s>=/])/.test(` ${m[2]}`) || /\[busy\]/.test(m[2])) continue;
    if (/\{\{\s*[^{}?]+?\s*\?\s*'[^']*…'\s*:/.test(m[3])) {
      found.push({
        rule: 'button-busy',
        line: lineAt(markup, m.index),
        what: 'says it is busy in words but draws no spinner',
      });
    }
  }
  found.push(...loadingViolations(markup));
  return found;
}

/**
 * The words a sentence starts with when it stands in for something on its way. A sentence about what the
 * cook has just done — "Saving…", "Asking…", "Writing this one again…" — reports an action, and is not one.
 */
const LOADING_VERB =
  '(?:Loading|Reading|Checking|Finding|Looking|Counting|Opening|Fetching|Comparing|Picking up|Taking you)\\b';
/**
 * Where such a sentence can be on screen: a text node (which may hold an apostrophe or an interpolation), or a
 * string in single or double quotes (an interpolation's or a binding's), each read whole.
 */
const LOADING_SENTENCES = [
  new RegExp(`>(\\s*(${LOADING_VERB}[^<]*?…)\\s*)<`, 'g'),
  new RegExp(`'(${LOADING_VERB}[^'\\n]*…)'`, 'g'),
  new RegExp(`"(${LOADING_VERB}[^"\\n]*…)"`, 'g'),
];
const VOID_ELEMENTS = new Set([
  'area',
  'base',
  'br',
  'col',
  'embed',
  'hr',
  'img',
  'input',
  'link',
  'meta',
  'source',
  'track',
  'wbr',
]);
/** The hidden-status class, as a whole class name: not `not-pc-sr-only`. */
const SR_ONLY = /\bclass=["'](?:[^"']*\s)?pc-sr-only(?=[\s"'])/;

/** Every element a position in a template sits inside, outermost first, each with its tag and attributes. */
function enclosingElements(markup, index) {
  const open = [];
  for (const m of markup.slice(0, index).matchAll(/<(\/?)([a-zA-Z][\w-]*)((?:[^>"']|"[^"]*"|'[^']*')*?)(\/?)>/g)) {
    const [, closing, tag, attributes, selfClosing] = m;
    if (closing) {
      const at = open.map((element) => element.tag).lastIndexOf(tag);
      if (at >= 0) open.splice(at);
    } else if (!selfClosing && !VOID_ELEMENTS.has(tag.toLowerCase())) {
      open.push({ tag, attributes });
    }
  }
  return open;
}

/**
 * `loading`: a sentence saying something is on its way, where the reader can see it. Inside a
 * `.pc-sr-only` element it is the one hidden status a loading area keeps, and is fine. As a button's own label it
 * is about what the button is doing: only a bare "Loading…" fails there, because "Loading more…" is the pager's
 * word and "Checking…" on a Check again button is the cook's own action. Text bound from code is not seen here.
 */
export function loadingViolations(markup) {
  const found = [];
  const candidates = LOADING_SENTENCES.flatMap((pattern) =>
    [...markup.matchAll(pattern)].map((m) => {
      const sentence = m.length > 2 ? m[2] : m[1];
      return { sentence: sentence.trim(), at: m.index + m[0].indexOf(sentence) };
    }),
  );
  for (const { sentence, at } of candidates) {
    // Inside the hidden status at any depth (a span within it included), it is the one status, and fine.
    const around = enclosingElements(markup, at);
    if (around.some((element) => SR_ONLY.test(element.attributes))) continue;
    const isButton = around.some(
      (element) => element.tag === 'button' || /\spcButton(?=[\s>=]|$)/.test(element.attributes),
    );
    if (isButton && sentence !== 'Loading…') continue;
    if (!isButton && sentence === 'Loading more…') {
      found.push({
        rule: 'loading',
        line: lineAt(markup, at),
        what: 'says "Loading more…" outside the button that loads it',
      });
      continue;
    }
    found.push({ rule: 'loading', line: lineAt(markup, at), what: `shows "${sentence}" in place of what is coming` });
  }
  return found;
}

/** The words a feature used to mark generated output before `pc-generated-label`, and the ones it says now. */
const GENERATED_LABEL =
  />\s*(Drafted by AI|Made by AI|Read by AI|Written by AI|Written for you|AI[ -]generated|AI[ -]suggested|AI draft|Generated(?: draft)?)\s*</gi;

/** What a routed page's own template must and must not hold. */
export function pageTemplateViolations(html) {
  const found = [];
  const markup = html.replace(/<!--[\s\S]*?-->/g, (comment) => comment.replace(/[^\n]/g, ' '));
  if (!/<pc-page-head[\s>]/.test(markup)) found.push({ rule: 'page-head', line: 1, what: 'has no <pc-page-head>' });
  for (const m of markup.matchAll(/<header[\s>]/g))
    found.push({ rule: 'page-head', line: lineAt(markup, m.index), what: 'renders its own <header>' });
  return found;
}

const MEASURE_PROPERTIES = /(?:^|[;{\s])(max-width|max-inline-size)\s*:\s*([^;]+)/g;
const PADDING_PROPERTIES = /(?:^|[;{\s])(padding(?:-inline|-left|-right)?)\s*:\s*([^;]+)/g;
/** A width a public page may frame a section with: one of its three, or the prose measure. */
const PUBLIC_WIDTH = /^var\(--pc-(?:public-width(?:-narrow|-wide)?|measure-prose)\)$/;
const LITERAL_LENGTH = /\d(?:\.\d+)?(?:rem|em|px|ch|vw|vh)/;

/** The inline part of a `padding` shorthand: the only value, the second, or the second and the fourth. */
function inlinePadding(value) {
  const parts = value.trim().split(/\s+(?![^(]*\))/);
  if (parts.length === 1) return [parts[0]];
  return parts.length === 4 ? [parts[1], parts[3]] : [parts[1]];
}

/**
 * `public-frame`, for one public stylesheet. A rule that caps a width and pads its sides is a section's frame,
 * and takes both from the public tokens. Outside the hero, no width is capped with a literal length, and no
 * section pads, caps or offsets its own host — the hairline between sections is drawn against the host.
 */
export function publicStylesheetViolations(css, { hero = false } = {}) {
  const found = hero ? [] : frameViolations(css).map((f) => ({ ...f, rule: 'public-frame' }));
  for (const rule of cssRules(css)) {
    const at = (index) => lineAt(rule.text, rule.bodyAt + index);
    const widths = [...rule.body.matchAll(MEASURE_PROPERTIES)];
    const sides = [...rule.body.matchAll(PADDING_PROPERTIES)].flatMap((m) =>
      (m[1] === 'padding' ? inlinePadding(m[2]) : [m[2].trim()]).map((value) => ({
        value,
        line: at(m.index + m[0].indexOf(m[1])),
      })),
    );
    const frames = widths.length > 0 && sides.length > 0;
    for (const m of widths) {
      const value = m[2].trim();
      const line = at(m.index + m[0].indexOf(m[1]));
      if (frames && !PUBLIC_WIDTH.test(value))
        found.push({ rule: 'public-frame', line, what: `frames a section at ${value} rather than a public width` });
      else if (!frames && !hero && LITERAL_LENGTH.test(value.replace(/var\([^)]*\)/g, '')))
        found.push({ rule: 'public-frame', line, what: `caps a measure at the literal ${value}` });
    }
    if (frames) {
      for (const side of sides.filter((s) => s.value !== 'var(--pc-public-gutter)' && s.value !== '0')) {
        found.push({
          rule: 'public-frame',
          line: side.line,
          what: `frames a section with the gutter ${side.value} rather than --pc-public-gutter`,
        });
      }
    }
  }
  return found;
}

/** An `<img>` binds this attribute: written plainly, as a property or as an attribute binding. */
const bindsAttribute = (tag, name) => new RegExp(`\\s(?:${name}|\\[${name}\\]|\\[attr\\.${name}\\])\\s*=`).test(tag);

/**
 * `public-h1`, `public-control` and `public-image`, for one public template. `headline` marks the template that owns
 * the page's `h1`.
 */
export function publicTemplateViolations(html, { headline = false } = {}) {
  const found = [];
  const markup = html.replace(/<!--[\s\S]*?-->/g, (comment) => comment.replace(/[^\n]/g, ' '));
  const h1s = [...markup.matchAll(/<(?:h1|pc-page-head)[\s>]/g)];
  if (headline && h1s.length !== 1)
    found.push({ rule: 'public-h1', line: 1, what: `renders ${h1s.length} <h1> rather than the page's one` });
  if (!headline)
    for (const m of h1s)
      found.push({
        rule: 'public-h1',
        line: lineAt(markup, m.index),
        what: 'renders an <h1> that is not the page headline',
      });
  for (const m of markup.matchAll(/<button\b[^>]*>/g)) {
    if (!/\s(?:pcButton|pcChip)(?=[\s>=])/.test(m[0]))
      found.push({
        rule: 'public-control',
        line: lineAt(markup, m.index),
        what: 'renders a <button> that is not pcButton',
      });
  }
  for (const m of markup.matchAll(/<img\b[^>]*>/g)) {
    const missing = ['alt', 'width', 'height'].filter((name) => !bindsAttribute(m[0], name));
    if (missing.length > 0)
      found.push({
        rule: 'public-image',
        line: lineAt(markup, m.index),
        what: `renders an <img> without ${missing.join(', ')}`,
      });
  }
  return found;
}

const read = (file) => readFileSync(file, 'utf8');
const imports = (source, loader) =>
  [...source.matchAll(new RegExp(`${loader}:\\s*\\(\\)\\s*=>\\s*import\\(\\s*['"]([^'"]+)['"]`, 'g'))].map((m) => m[1]);

/** Component files reachable from a route table, following lazy child tables. */
function routedComponents(routesFile, seen = new Set()) {
  if (seen.has(routesFile)) return [];
  seen.add(routesFile);
  const source = read(routesFile);
  const here = dirname(routesFile);
  return [
    ...imports(source, 'loadComponent').map((path) => resolve(here, `${path}.ts`)),
    ...imports(source, 'loadChildren').flatMap((path) => routedComponents(resolve(here, `${path}.ts`), seen)),
  ];
}

/** A component's inline `styles` and inline `template`, each with the line it starts on in the `.ts` file. */
export function inlineParts(source) {
  const parts = {};
  const styles = source.match(/styles:\s*(\[[\s\S]*?\]|`[\s\S]*?`|'[^']*')\s*,?\s*\n/);
  // The array brackets and string delimiters go, or the first selector would read "[`:host" and match nothing.
  if (styles)
    parts.styles = {
      text: styles[1].replace(/^\[|\]$/g, ' ').replace(/[`'"]/g, ' '),
      line: lineAt(source, styles.index + styles[0].indexOf(styles[1])),
    };
  const template = source.match(/template:\s*`([\s\S]*?)`/);
  if (template)
    parts.template = { text: template[1], line: lineAt(source, template.index + template[0].indexOf('`') + 1) };
  return parts;
}

/**
 * `tone`, for a component's own code: a feature that sets a tone from TypeScript — a `host` binding,
 * `setAttribute`, `Renderer2`, `style.setProperty` — rather than from its route. Comments and the inline
 * template and styles are left out: the first say nothing, and the other two are read by their own rules.
 */
export function scriptViolations(source) {
  const found = [];
  const inline = inlineParts(source);
  let code = source.replace(/\/\*[\s\S]*?\*\/|(^|[^:'"`])\/\/[^\n]*/g, (comment) => comment.replace(/[^\n]/g, ' '));
  for (const part of [inline.template, inline.styles]) {
    if (part) code = code.replace(part.text, part.text.replace(/[^\n]/g, ' '));
  }
  for (const m of code.matchAll(/data-pc-tone|setProperty\(\s*['"`](--pc-tone[\w-]*)/g)) {
    found.push({
      rule: 'tone',
      line: lineAt(code, m.index),
      what: m[1] ? `sets ${m[1]} from code` : 'sets data-pc-tone from code',
    });
  }
  for (const m of code.matchAll(/createElement\(\s*['"`]iframe|<iframe\b/g)) {
    found.push({ rule: 'ad-slot', line: lineAt(code, m.index), what: 'makes a frame from code' });
  }
  for (const m of code.matchAll(/data-pc-enter/g)) {
    found.push({ rule: 'enter', line: lineAt(code, m.index), what: 'sets data-pc-enter from code' });
  }
  return found;
}

/**
 * Sorts what was found by the exemption list: what still stands, and which exemptions excuse nothing any
 * more. An exemption covers one rule in one file and nothing wider.
 */
export function judge(failures, exemptions) {
  const covers = (e, f) => e.file === f.file && e.rule === f.rule;
  return {
    standing: failures.filter((f) => !exemptions.some((e) => covers(e, f))),
    stale: exemptions.filter((e) => !failures.some((f) => covers(e, f))),
  };
}

function filesUnder(dir) {
  return readdirSync(dir, { withFileTypes: true }).flatMap((entry) => {
    const path = join(dir, entry.name);
    return entry.isDirectory() ? filesUnder(path) : [path];
  });
}

function run() {
  const name = (file) => relative(root, file).replace(/\\/g, '/');
  const failures = [];
  const report = (file, offset, found) =>
    failures.push(...found.map((f) => ({ ...f, file: name(file), line: f.line + offset })));

  // Signed-in pages: the frame and the page head. The site frame frames them.
  const pages = [...new Set(routedComponents(signedInRoutes))].filter(
    (file) => existsSync(file) && !OUTSIDE.test(file),
  );
  // Public routed pages: each one's own template holds its one h1.
  const publicPages = [...new Set(routedComponents(publicRoutes))].filter(
    (file) => existsSync(file) && !OUTSIDE.test(file) && PUBLIC_PAGE.test(file),
  );
  if (pages.length === 0 || publicPages.length === 0) {
    console.error(
      'check-page-contract: found no routed pages in one of the route tables, so nothing was checked. Update this check.',
    );
    return 1;
  }

  for (const page of pages) {
    const source = read(page);
    const here = dirname(page);
    const inline = inlineParts(source);
    for (const m of source.matchAll(/styleUrls?:\s*(\[[^\]]*\]|['"][^'"]+['"])/g)) {
      for (const url of m[1].matchAll(/['"]([^'"]+)['"]/g))
        report(resolve(here, url[1]), 0, frameViolations(read(resolve(here, url[1]))));
    }
    if (inline.styles) report(page, inline.styles.line - 1, frameViolations(inline.styles.text));
    const templateUrl = source.match(/templateUrl:\s*['"]([^'"]+)['"]/);
    if (templateUrl)
      report(resolve(here, templateUrl[1]), 0, pageTemplateViolations(read(resolve(here, templateUrl[1]))));
    else if (inline.template) report(page, inline.template.line - 1, pageTemplateViolations(inline.template.text));
  }

  const headlines = new Set(
    publicPages.flatMap((page) => {
      const url = read(page).match(/templateUrl:\s*['"]([^'"]+)['"]/);
      return url ? [resolve(dirname(page), url[1])] : [];
    }),
  );

  const all = filesUnder(appDir).filter((file) => !OUTSIDE.test(file) && !file.endsWith('.spec.ts'));
  const files = all.filter((file) => !PUBLIC_PAGE.test(file));
  for (const file of files) {
    const feature = FEATURE.test(file);
    const markup = (html) => [
      ...templateViolations(html),
      ...(feature ? featureTemplateViolations(html) : []),
      ...(AFFILIATE_PART.test(file) ? [] : affiliateViolations(html)),
      ...(AD_PART.test(file) ? [] : adViolations(html)),
    ];
    if (file.endsWith('.scss') || file.endsWith('.css')) report(file, 0, stylesheetViolations(read(file)));
    else if (file.endsWith('.html')) report(file, 0, markup(read(file)));
    else if (file.endsWith('.ts')) {
      const inline = inlineParts(read(file));
      if (inline.styles) report(file, inline.styles.line - 1, stylesheetViolations(inline.styles.text));
      if (inline.template) report(file, inline.template.line - 1, markup(inline.template.text));
      report(file, 0, scriptViolations(read(file)));
    }
  }

  // The public pages: every part rule, and their own shape in place of the frame.
  const publicFiles = all.filter((file) => PUBLIC_PAGE.test(file));
  for (const file of publicFiles) {
    const markupFound = (html) => [
      ...templateViolations(html).filter((f) => f.rule !== 'one-h1'),
      ...featureTemplateViolations(html),
      ...affiliateViolations(html),
      ...adViolations(html, { mayPlace: AD_PAGE.test(file) }),
      ...publicTemplateViolations(html, { headline: headlines.has(file) }),
    ];
    const styleFound = (css) => [...stylesheetViolations(css), ...publicStylesheetViolations(css)];
    if (file.endsWith('.scss') || file.endsWith('.css')) report(file, 0, styleFound(read(file)));
    else if (file.endsWith('.html')) report(file, 0, markupFound(read(file)));
    else if (file.endsWith('.ts')) {
      const inline = inlineParts(read(file));
      if (inline.styles) report(file, inline.styles.line - 1, styleFound(inline.styles.text));
      if (inline.template) report(file, inline.template.line - 1, markupFound(inline.template.text));
      report(file, 0, scriptViolations(read(file)));
    }
  }

  const { standing, stale } = judge(failures, EXEMPTIONS);

  if (standing.length > 0 || stale.length > 0) {
    const lines = ['check-page-contract: the page contract is broken.'];
    for (const id of Object.keys(RULES)) {
      const mine = standing.filter((f) => f.rule === id);
      if (mine.length === 0) continue;
      lines.push('', `[${id}] ${RULES[id]}`, ...mine.map((f) => `  ${f.file}:${f.line}: ${f.what}`));
    }
    if (stale.length > 0) {
      lines.push(
        '',
        'Exemptions that excuse nothing any more — delete them from EXEMPTIONS:',
        ...stale.map((e) => `  ${e.file} [${e.rule}]`),
      );
    }
    lines.push(
      '',
      'Fix the file, or list it in EXEMPTIONS in scripts/check-page-contract.mjs with the reason.',
      'See src/web/DESIGN-SYSTEM.md, "Composing a page".',
    );
    console.error(lines.join('\n'));
    return 1;
  }

  console.log(
    `check-page-contract: ${pages.length} signed-in pages, ${publicPages.length} public pages and ${files.length + publicFiles.length} files hold to the page contract (${EXEMPTIONS.length} exemptions).`,
  );
  return 0;
}

if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href) process.exit(run());
