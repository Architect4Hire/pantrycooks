// Proves each rule of check-page-contract.mjs fires on the drift it names and stays quiet on the library's
// own way of doing the same thing. Run by `npm test` before the check itself: a rule that silently matches
// nothing would pass every page for ever.

import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';

import {
  adViolations,
  affiliateViolations,
  EXEMPTIONS,
  RULES,
  frameViolations,
  inlineParts,
  judge,
  pageTemplateViolations,
  publicStylesheetViolations,
  publicTemplateViolations,
  featureTemplateViolations,
  scriptViolations,
  stylesheetViolations,
  templateViolations,
} from './check-page-contract.mjs';

const rules = (found) => found.map((f) => f.rule);

test('frame: a routed page may not pad, cap or offset its own host', () => {
  for (const declaration of [
    'padding: 1rem',
    'padding-inline: 1rem',
    'max-width: 80rem',
    'margin: 0 auto',
    'width: 60rem',
    'max-inline-size: 60rem',
  ]) {
    assert.deepEqual(rules(frameViolations(`:host { display: block; ${declaration}; }`)), ['frame'], declaration);
  }
  assert.deepEqual(rules(frameViolations(':host(.wide), .x { padding: 0; }')), ['frame']);
});

test('frame: a host may still be a block, a grid or a container, and children may pad themselves', () => {
  assert.deepEqual(
    frameViolations(':host { display: grid; gap: 1rem; min-width: 0; container: page / inline-size; }'),
    [],
  );
  assert.deepEqual(frameViolations('.card { padding: 1rem; max-width: 40rem; }'), []);
  assert.deepEqual(frameViolations('/* :host { padding: 1rem; } */ :host { display: block; }'), []);
});

test('frame: names the line the declaration is on', () => {
  assert.equal(frameViolations(':host {\n  display: block;\n  padding: 1rem;\n}')[0].line, 3);
});

test('one-h1: no template prints its own h1', () => {
  assert.deepEqual(rules(templateViolations('<section>\n<h1 id="x">Recipes</h1></section>')), ['one-h1']);
  assert.deepEqual(templateViolations('<pc-page-head heading="Recipes" /><h2>Drafts</h2><!-- <h1>old</h1> -->'), []);
});

test('page-head: a routed page opens with pc-page-head and draws no header', () => {
  assert.deepEqual(rules(pageTemplateViolations('<header><p>Recipes</p></header>')), ['page-head', 'page-head']);
  assert.deepEqual(pageTemplateViolations('<pc-page-head heading="Recipes"></pc-page-head><pc-toolbar />'), []);
});

test('page-head: no stylesheet draws a page header or a back link', () => {
  // Written out rather than read from the script, so dropping a name from the script fails here.
  for (const name of [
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
  ]) {
    assert.deepEqual(rules(stylesheetViolations(`.${name} { margin: 0; }`)), ['page-head'], name);
  }
  assert.deepEqual(stylesheetViolations('.back-note, .background { margin: 0; }'), []);
  // A feature styling a slot of the head redraws the head.
  assert.deepEqual(
    rules(stylesheetViolations('[pcPageHeadMedia] { border-radius: 0; } [pcPageHeadIcon] svg { width: 2rem; }')),
    ['page-head', 'page-head'],
  );
  // The common words stay free: a card's own icon or a picture panel is not the head's.
  assert.deepEqual(
    stylesheetViolations('.icon { width: 1rem; } .media { aspect-ratio: 1; } .thumbnail { width: 4rem; }'),
    [],
  );
});

test('card-grid: no stylesheet lays out its own grid of cards', () => {
  assert.deepEqual(rules(stylesheetViolations('.grid { display: grid; }')), ['card-grid']);
  assert.deepEqual(
    rules(stylesheetViolations('.tiles { grid-template-columns: repeat(auto-fill, minmax(10rem, 1fr)); }')),
    ['card-grid'],
  );
  assert.deepEqual(
    rules(stylesheetViolations('.tiles { grid-template-columns: repeat( auto-fit, minmax(10rem, 1fr)); }')),
    ['card-grid'],
  );
  assert.deepEqual(stylesheetViolations('.pair { display: grid; grid-template-columns: minmax(0, 1fr) auto; }'), []);
});

test('ruled-list: the library owns ruled rows and the paper they sit on', () => {
  assert.deepEqual(rules(stylesheetViolations('.ingredient-lines li { border-bottom: 1px solid; }')), ['ruled-list']);
  assert.deepEqual(rules(stylesheetViolations('.method-steps { gap: 1rem; } .notepad { padding: 1rem; }')), [
    'ruled-list',
    'ruled-list',
  ]);
  // A name that only contains one of these is not the part.
  assert.deepEqual(stylesheetViolations('.ruled-note { margin: 0; } .sheet > li { margin: 0; }'), []);
});

test('facts, stepper, chip and toolbar-field: the library owns each', () => {
  assert.deepEqual(rules(stylesheetViolations('.facts { margin: 0; } .fact dt { font-size: 1rem; }')), [
    'facts',
    'facts',
  ]);
  assert.deepEqual(rules(stylesheetViolations('.step-list { margin: 0; }')), ['stepper']);
  assert.deepEqual(rules(stylesheetViolations('.chip { cursor: pointer; }')), ['chip']);
  assert.deepEqual(rules(stylesheetViolations('.board { display: flex; } .lane { flex: 1; }')), ['board', 'board']);
  assert.deepEqual(stylesheetViolations('.board-card-title { margin: 0; } .columns { display: grid; }'), []);
  assert.deepEqual(rules(stylesheetViolations('.search-field input { border: 0; }')), ['toolbar-field']);
  assert.deepEqual(rules(stylesheetViolations("input[type='search'] { border: 0; }")), ['toolbar-field']);
  assert.deepEqual(
    stylesheetViolations('.steps-disclosure summary { font-weight: 700; } .chip-note { margin: 0; }'),
    [],
  );
});

test('stat-tile: a feature draws no figure tile of its own', () => {
  assert.deepEqual(
    rules(stylesheetViolations('.stat { font-size: 3rem; } .kpi-value { margin: 0; } .figure-tile { padding: 1rem; }')),
    ['stat-tile', 'stat-tile'],
  );
  // A table's figure cell and a statistic named in prose are not tiles.
  assert.deepEqual(stylesheetViolations('.figure { font-variant-numeric: tabular-nums; } .status { color: red; }'), []);
});

test('option-card: a feature draws no option or concept card of its own', () => {
  assert.deepEqual(
    rules(stylesheetViolations('.concept-title { font-weight: 700; } .option-card { padding: 1rem; }')),
    ['option-card', 'option-card'],
  );
  // A list of concepts is a grid the card-grid rule already owns, and an optional field is not an option card.
  assert.deepEqual(stylesheetViolations('.concept-list { gap: 1rem; } .optional { color: red; }'), []);
});

test('enter: a feature animates no entrance of its own', () => {
  assert.deepEqual(rules(stylesheetViolations('.result { animation: pc-enter 200ms; }')), ['enter']);
  assert.deepEqual(rules(stylesheetViolations('@keyframes pc-enter { from { opacity: 0; } }')), ['enter']);
  assert.deepEqual(
    rules(
      stylesheetViolations(
        '.row { animation-duration: var(--pc-duration-enter); animation-delay: var(--pc-enter-stagger); translate: 0 var(--pc-enter-distance); }',
      ),
    ),
    ['enter', 'enter', 'enter'],
  );
  assert.deepEqual(rules(stylesheetViolations('[data-pc-enter] .row { opacity: 1; }')), ['enter']);
  assert.deepEqual(rules(templateViolations('<div data-pc-enter></div>')), ['enter']);
  assert.deepEqual(rules(scriptViolations("el.setAttribute('data-pc-enter', '');")), ['enter']);
  // A page may ask for the entrance; what it may not do is draw one. Other motion is not this rule's.
  assert.deepEqual(
    stylesheetViolations('.panel { animation: pc-panel-in var(--pc-duration-normal) var(--pc-ease); }'),
    [],
  );
  assert.deepEqual(templateViolations('<ul [pcEnter]="ready()"></ul>'), []);
  assert.deepEqual(stylesheetViolations('/* --pc-enter-stagger is the library\u2019s */ .row { gap: 1rem; }'), []);
});

test('toolbar-field: a search input sits in pc-search-field, or in pc-field when it has a visible label', () => {
  assert.deepEqual(rules(templateViolations('<div class="search"><input type="search" /></div>')), ['toolbar-field']);
  assert.deepEqual(
    rules(
      templateViolations(
        '<pc-search-field label="x"><input type="search" /></pc-search-field>\n<input type="search" />',
      ),
    ),
    ['toolbar-field'],
  );
  assert.deepEqual(templateViolations('<pc-search-field label="x"><input type="search" /></pc-search-field>'), []);
  assert.deepEqual(templateViolations('<pc-field label="Search"><input type="search" /></pc-field>'), []);
});

test('tone: a feature neither sets a tone nor declares the tone tokens; it may read them', () => {
  assert.deepEqual(rules(templateViolations('<section data-pc-tone="basil"></section>')), ['tone']);
  assert.deepEqual(rules(templateViolations('<div [attr.data-pc-tone]="tone()"></div>')), ['tone']);
  assert.deepEqual(rules(stylesheetViolations(':host { --pc-tone: var(--pc-basil); --pc-tone-text: red; }')), [
    'tone',
    'tone',
  ]);
  assert.deepEqual(rules(stylesheetViolations('[data-pc-tone="basil"] .title { color: red; }')), ['tone']);
  assert.deepEqual(stylesheetViolations('.title { color: var(--pc-tone-text); border-color: var(--pc-tone); }'), []);
  assert.deepEqual(templateViolations('<p class="tone-note">A tone of voice.</p>'), []);
  assert.deepEqual(
    rules(templateViolations('<div style="--pc-tone: red"></div><div [style.--pc-tone-text]="x"></div>')),
    ['tone', 'tone'],
  );
  assert.deepEqual(templateViolations('<div style="color: var(--pc-tone-text)"></div>'), []);
});

test('tone: nor sets one from code; a comment saying so, and an inline template read elsewhere, are not counted twice', () => {
  assert.deepEqual(rules(scriptViolations("@Component({ host: { '[attr.data-pc-tone]': 'tone()' } })")), ['tone']);
  assert.deepEqual(rules(scriptViolations("el.setAttribute('data-pc-tone', 'basil');")), ['tone']);
  assert.deepEqual(rules(scriptViolations("el.style.setProperty('--pc-tone', 'red');")), ['tone']);
  assert.deepEqual(
    scriptViolations(
      "// the frame sets data-pc-tone\n/* and data-pc-tone here */ const x = getComputedStyle(el).getPropertyValue('--pc-tone');",
    ),
    [],
  );
  assert.deepEqual(scriptViolations('@Component({ template: `<div [attr.data-pc-tone]="t"></div>`, })'), []);
});

test('generated: a template writes no label for generated output of its own', () => {
  const labels =
    '<pc-badge tone="amber">Written for you</pc-badge><span>AI generated</span><b> Generated </b><i>Drafted by AI</i><span>Generated draft</span>' +
    '<pc-badge>AI suggested</pc-badge><span>AI Generated</span><em>Written For You</em>';
  assert.deepEqual(rules(templateViolations(labels)), Array(8).fill('generated'));
  // The library's label, a sentence that mentions one, a heading in the cook's terms and a kind bound from code.
  const fine =
    '<pc-generated-label kind="picture" /><p>These words were written for you from the recipe.</p>' +
    '<h3>What was written for you</h3><pc-badge>{{ kindLabel() }}</pc-badge><!-- <b>Generated</b> -->';
  assert.deepEqual(templateViolations(fine), []);
});

test('illustration: a feature draws no empty-state art of its own', () => {
  assert.deepEqual(rules(stylesheetViolations('.illustration { width: 7rem; } .empty-art svg { stroke: red; }')), [
    'illustration',
    'illustration',
  ]);
  assert.deepEqual(stylesheetViolations('.illustration-credit { font-size: 12px; } .art-direction { margin: 0; }'), []);
  // A card with no picture takes pc-media-card's panel, by class name or by its tokens.
  assert.deepEqual(
    rules(stylesheetViolations('.no-picture { aspect-ratio: 4 / 3; } .tile { background: var(--pc-tone-panel); }')),
    ['illustration', 'illustration'],
  );
  assert.deepEqual(stylesheetViolations('.panel { padding: 1rem; } .placeholder { color: var(--pc-tone-text); }'), []);
  assert.deepEqual(rules(featureTemplateViolations('<div><svg viewBox="0 0 10 10"><path d="M0 0"/></svg></div>')), [
    'illustration',
  ]);
  assert.deepEqual(
    featureTemplateViolations(
      '<!-- an <svg> once lived here --><pc-illustration name="recipe" /><img src="x.png" alt="">',
    ),
    [],
  );
});

test('skeleton: a feature draws no placeholder or shimmer of its own', () => {
  assert.deepEqual(rules(stylesheetViolations('.skeleton { height: 1rem; } .shimmer { opacity: .5; }')), [
    'skeleton',
    'skeleton',
  ]);
  assert.deepEqual(
    rules(
      stylesheetViolations(
        '@keyframes pulse { from { background-position: 100% 0; } to { background-position: 0 0; } }',
      ),
    ),
    ['skeleton', 'skeleton'],
  );
  assert.deepEqual(
    stylesheetViolations(
      '@keyframes fade { from { opacity: 0; } to { opacity: 1; } } .hero { background-position: center; }',
    ),
    [],
  );
  assert.deepEqual(rules(stylesheetViolations('.skeleton-row { height: 1rem; }')), ['skeleton']);
  assert.deepEqual(rules(stylesheetViolations('.placeholder { background: var(--pc-skeleton-base); }')), ['skeleton']);
  assert.deepEqual(
    stylesheetViolations('.placeholder { background: var(--pc-surface-subtle); } .bone-in { margin: 0; }'),
    [],
  );
});

test('spinner: a feature draws no spinner of its own', () => {
  assert.deepEqual(
    rules(stylesheetViolations('.spinner { width: 1rem; } .loader { opacity: .5; } .spin { display: block; }')),
    ['spinner', 'spinner', 'spinner'],
  );
  assert.deepEqual(rules(stylesheetViolations('.loading-spinner { width: 1rem; } .loader-ring { width: 2rem; }')), [
    'spinner',
    'spinner',
  ]);
  assert.deepEqual(rules(stylesheetViolations('.spinner-dot { width: 1rem; }')), ['spinner']);
  assert.deepEqual(rules(stylesheetViolations('@keyframes turn { to { rotate: 360deg; } }')), ['spinner']);
  assert.deepEqual(
    rules(stylesheetViolations('@keyframes turn { from { transform: rotate(0); } to { transform: rotate(1turn); } }')),
    ['spinner', 'spinner'],
  );
  // A rotated element that does not turn, and words that merely contain the letters.
  assert.deepEqual(
    stylesheetViolations('.chevron { rotate: 90deg; } .spine { margin: 0; } .spinach { color: green; }'),
    [],
  );
});

test('loading: no visible sentence stands in for something on its way', () => {
  const visible = [
    '<p class="pc-muted" role="status">Loading your tags…</p>',
    '<pc-card><p class="plain" role="status">Reading your day…</p></pc-card>',
    '<p role="status">Checking this recipe…</p>',
    '<span>Finding your recipes…</span>',
    '<p class="pc-muted">Picking up where you left off…</p>',
    // A string in an interpolation or a binding is on screen too.
    '<p class="placeholder">{{ ready() ? "" : "Loading the library…" }}</p>',
    `<input [placeholder]="found ? 'Start typing…' : 'Loading labels…'" />`,
    // An apostrophe or an interpolation inside the sentence does not hide it.
    '<p class="pc-muted">Loading the cook\'s notes…</p>',
    '<p>Loading {{ count() }} recipes…</p>',
    `<p>{{ x ? "Loading what you've made…" : '' }}</p>`,
    // A class that only ends in the hidden-status name is not it.
    '<p class="not-pc-sr-only" role="status">Loading the plan…</p>',
  ];
  for (const html of visible) assert.deepEqual(rules(templateViolations(html)), ['loading'], html);

  // A bare "Loading…" on a button, and "Loading more…" anywhere but its button.
  assert.deepEqual(
    rules(
      templateViolations(
        `<button pcButton type="button" [busy]="busy()">{{ busy() ? 'Loading…' : 'Load older versions' }}</button>`,
      ),
    ),
    ['loading'],
  );
  assert.deepEqual(rules(templateViolations('<p class="pc-muted">Loading more…</p>')), ['loading']);
  assert.equal(templateViolations('<div>\n  <p>Reading your board…</p>\n</div>')[0].line, 2);
});

test('loading: the one hidden status, a pager saying "Loading more…" and a button saying what it is doing are fine', () => {
  const fine = [
    `<p class="pc-sr-only" role="status" aria-live="polite">{{ loading() ? 'Loading your week…' : '' }}</p>`,
    '<span class="pc-sr-only loading-status" role="status">Reading the text…</span>',
    `<button pcButton type="button" [busy]="loadingMore()">{{ loadingMore() ? 'Loading more…' : 'Load more' }}</button>`,
    `<a pcButton variant="secondary" [busy]="reloading()">{{ reloading() ? 'Loading the latest…' : 'Load the latest' }}</a>`,
    `<button pcButton type="button" [busy]="retrying()">{{ retrying() ? 'Checking…' : 'Check again' }}</button>`,
    // What the cook has just done is not something on its way.
    '<p class="pc-muted" role="status">Saving your words…</p><p role="status">Asking for your posts…</p>',
    // A sentence that is not a stand-in, a sentence bound from code, and a comment.
    '<p>Reading it uses a little of your AI allowance.</p><p>{{ copy.listsLoading }}</p><!-- <p>Loading…</p> -->',
    // Inside a closed element and back out again: the status is the sr-only one, not its sibling's.
    `<p class="pc-muted">Ready.</p><p class="pc-sr-only" role="status">{{ x ? 'Loading the plan…' : '' }}</p>`,
    // At any depth inside the hidden status, or inside the button: a span within either is still theirs.
    `<p class="pc-sr-only" role="status"><span>{{ x ? 'Loading the plan…' : '' }}</span></p>`,
    '<div class="pc-sr-only"><p role="status">Loading the plan…</p></div>',
    '<button pcButton type="button"><span>Loading more…</span></button>',
    `<p class="loading-status pc-sr-only" role="status">{{ x ? "Loading what you've made…" : '' }}</p>`,
  ];
  for (const html of fine) assert.deepEqual(templateViolations(html), [], html);
});

test('button-busy: a pcButton says it is waiting through busy, never an aria-busy of its own', () => {
  const handRolled = [
    '<button pcButton type="button" [attr.aria-busy]="saving() ? \'true\' : null">Save</button>',
    '<button pcButton type="submit" [disabled]="submitting()" [attr.aria-busy]="submitting()">Sign in</button>',
    '<a pcButton aria-busy="true" href="#">Open</a>',
    '<button\n  pcButton\n  [attr.aria-disabled]="count() > 0 ? \'true\' : null"\n  [attr.aria-busy]="count() > 0"\n>Ask</button>',
  ];
  for (const markup of handRolled) assert.deepEqual(rules(templateViolations(markup)), ['button-busy'], markup);
  assert.equal(
    templateViolations('<p>One</p>\n<button\n  pcButton\n  [attr.aria-busy]="saving()"\n>Save</button>')[0].line,
    2,
  );

  // The library's input; a region that is busy, which is not a button; and a button that is not the library's.
  const fine =
    '<button pcButton type="button" [busy]="saving()" [attr.aria-disabled]="saving() ? \'true\' : null">Save</button>' +
    '<section [attr.aria-busy]="loading()"><button pcButton>Refresh</button></section>' +
    '<button class="link" [attr.aria-busy]="busy()">Undo</button>' +
    '<!-- <button pcButton [attr.aria-busy]="x">Old</button> -->';
  assert.deepEqual(templateViolations(fine), []);
});

test('button-busy: a pcButton whose words say it is busy draws the spinner too', () => {
  const wordsOnly = [
    `<button pcButton type="button" [disabled]="saving()">{{ saving() ? 'Saving…' : 'Save' }}</button>`,
    `<button\n  pcButton\n  [disabled]="busy() === 'archive'"\n>\n  {{ busy() === 'archive' ? 'Working…' : 'Archive' }}\n</button>`,
    `<a pcButton href="#">{{ opening() ? 'Opening…' : 'Open' }}</a>`,
  ];
  for (const markup of wordsOnly) assert.deepEqual(rules(templateViolations(markup)), ['button-busy'], markup);

  // With the spinner; words that are not a wait; and a button that is not the library's.
  const fine =
    `<button pcButton [busy]="saving()">{{ saving() ? 'Saving…' : 'Save' }}</button>` +
    `<button pcButton>{{ open() ? 'Close' : 'More options' }}</button><button pcButton>Archive…</button>` +
    `<button class="link">{{ saving() ? 'Saving…' : 'Save' }}</button>`;
  assert.deepEqual(templateViolations(fine), []);
});

test('drawer: a feature positions nothing against the viewport', () => {
  assert.deepEqual(rules(stylesheetViolations('.panel { position: fixed; transform: translateX(100%); }')), [
    'drawer',
    'drawer',
  ]);
  assert.deepEqual(stylesheetViolations('.bar { position: sticky; top: 0; }'), []);
});

test('utilities: the global utilities are neither redeclared nor kept under a private name', () => {
  for (const name of ['pc-muted', 'pc-actions', 'pc-disclosure', 'muted', 'actions']) {
    assert.deepEqual(rules(stylesheetViolations(`.card .${name} { margin: 0; }`)), ['utilities'], name);
  }
  assert.deepEqual(stylesheetViolations('.row-actions, .actions-note, .muted-count { margin: 0; }'), []);
});

test('scss: a nested rule is judged under the selector Sass writes for it', () => {
  assert.deepEqual(rules(stylesheetViolations('.card {\n  .chip { cursor: pointer; }\n}')), ['chip']);
  assert.deepEqual(rules(stylesheetViolations('.card { &.facts { margin: 0; } }')), ['facts']);
  assert.deepEqual(rules(stylesheetViolations('.list, .grid-note { & > .muted { margin: 0; } }')), ['utilities']);
  assert.deepEqual(rules(stylesheetViolations('.board { margin: 0; &-card-title { margin: 0; } }')), ['board']);
  assert.equal(stylesheetViolations('.card {\n  color: red;\n  .chip { cursor: pointer; }\n}')[0].line, 3);
});

test("scss: a nested rule does not hide its parent's own declarations", () => {
  assert.deepEqual(rules(frameViolations(':host {\n  display: block;\n  .inner { margin: 0; }\n  padding: 1rem;\n}')), [
    'frame',
  ]);
  assert.equal(frameViolations(':host {\n  display: block;\n  .inner { margin: 0; }\n  padding: 1rem;\n}')[0].line, 4);
  assert.deepEqual(rules(frameViolations(':host { @media (min-width: 40rem) { padding: 1rem; } }')), ['frame']);
  assert.deepEqual(frameViolations(':host { display: block; .inner { padding: 1rem; } }'), []);
  assert.deepEqual(rules(stylesheetViolations('.panel { position: fixed; .x { margin: 0; } }')), ['drawer']);
});

test('scss: a line comment is not a rule, and a `//` in a url or a string is not a comment', () => {
  assert.deepEqual(stylesheetViolations('// .chip { cursor: pointer; }\n.card { margin: 0; } // .muted'), []);
  assert.deepEqual(rules(stylesheetViolations('.a { background: url(https://x.test/a.png); } .chip { margin: 0; }')), [
    'chip',
  ]);
  assert.deepEqual(rules(stylesheetViolations(".a::before { content: '//'; } .chip { margin: 0; }")), ['chip']);
  assert.deepEqual(rules(stylesheetViolations('@use "sass:math";\n.card-#{$x} { margin: 0; } .chip { margin: 0; }')), [
    'chip',
  ]);
});

test('inline styles and templates are read from a component file, at their own lines', () => {
  const parts = inlineParts(
    '@Component({\n  template: `\n    <h1>Hi</h1>\n  `,\n  styles: [\n    `\n      .muted { margin: 0; }\n    `,\n  ],\n})',
  );
  assert.deepEqual(rules(templateViolations(parts.template.text)), ['one-h1']);
  assert.equal(parts.template.line - 1 + templateViolations(parts.template.text)[0].line, 3);
  assert.deepEqual(rules(stylesheetViolations(parts.styles.text)), ['utilities']);
});

test('an exemption excuses one rule in one file, and one that excuses nothing is reported', () => {
  const failures = [
    { file: 'src/app/a.scss', rule: 'facts', line: 3 },
    { file: 'src/app/a.scss', rule: 'chip', line: 9 },
    { file: 'src/app/b.scss', rule: 'facts', line: 1 },
  ];
  const exemptions = [
    { file: 'src/app/a.scss', rule: 'facts', reason: 'prints' },
    { file: 'src/app/gone.scss', rule: 'drawer', reason: 'was fixed since' },
  ];
  const { standing, stale } = judge(failures, exemptions);
  assert.deepEqual(
    standing.map((f) => `${f.file} ${f.rule}`),
    ['src/app/a.scss chip', 'src/app/b.scss facts'],
  );
  assert.deepEqual(
    stale.map((e) => e.file),
    ['src/app/gone.scss'],
  );
  assert.deepEqual(judge(failures, []).standing, failures);
});

test('rules nested in @media are read, and a stylesheet with none is quiet', () => {
  assert.deepEqual(rules(stylesheetViolations('@media (max-width: 40rem) {\n  .facts { margin: 0; }\n}')), ['facts']);
  assert.equal(stylesheetViolations('@media print {\n  .a { color: red; }\n  .muted { margin: 0; }\n}')[0].line, 3);
  assert.deepEqual(stylesheetViolations(''), []);
  assert.deepEqual(inlineParts("@Component({ templateUrl: './x.html' })"), {});
});

test('public-frame: a section is framed from the public tokens, and its host is not', () => {
  const section = (width, padding) => `.section { max-width: ${width}; margin: 0 auto; padding: ${padding}; }`;
  for (const width of [
    'var(--pc-public-width)',
    'var(--pc-public-width-narrow)',
    'var(--pc-public-width-wide)',
    'var(--pc-measure-prose)',
  ]) {
    assert.deepEqual(
      publicStylesheetViolations(section(width, 'var(--pc-public-section-space) var(--pc-public-gutter)')),
      [],
      width,
    );
  }
  assert.deepEqual(
    rules(publicStylesheetViolations(section('72rem', 'var(--pc-public-section-space) var(--pc-public-gutter)'))),
    ['public-frame'],
  );
  assert.deepEqual(
    rules(publicStylesheetViolations(section('var(--pc-page-width-standard)', '0 var(--pc-public-gutter)'))),
    ['public-frame'],
  );
  assert.deepEqual(
    rules(publicStylesheetViolations(section('var(--pc-public-width)', 'var(--pc-space-10) var(--pc-space-6)'))),
    ['public-frame'],
  );
  assert.deepEqual(
    rules(publicStylesheetViolations(section('var(--pc-public-width)', '1rem 2rem 1rem var(--pc-public-gutter)'))),
    ['public-frame'],
  );
  assert.deepEqual(
    rules(publicStylesheetViolations('.s { max-width: var(--pc-public-width); padding-inline: 1.5rem; }')),
    ['public-frame'],
  );
  assert.deepEqual(rules(publicStylesheetViolations(':host { display: block; padding: 1rem; }')), ['public-frame']);
});

test('public-frame: a measure inside a section is a token; only the hero sizes its own parts', () => {
  assert.deepEqual(rules(publicStylesheetViolations('.intro { max-width: 42rem; margin: 0 auto; }')), ['public-frame']);
  assert.deepEqual(rules(publicStylesheetViolations('.intro { max-inline-size: min(100%, 30ch); }')), ['public-frame']);
  assert.deepEqual(
    publicStylesheetViolations(
      '.intro { max-width: var(--pc-measure-prose); } .t { max-width: 100%; } .n { max-width: none; }',
    ),
    [],
  );
  assert.deepEqual(
    publicStylesheetViolations('.subheadline { max-width: 36rem; } :host { max-width: 34rem; margin-inline: auto; }', {
      hero: true,
    }),
    [],
  );
  // The hero still frames itself from the tokens: it draws its parts, not its own gutter.
  const literalHero = '.hero { max-width: 76rem; margin: 0 auto; padding: 1rem 1.5rem 2rem; }';
  assert.deepEqual(rules(publicStylesheetViolations(literalHero, { hero: true })), ['public-frame', 'public-frame']);
});

test('public-h1: one per public page, in the template that owns it', () => {
  assert.deepEqual(publicTemplateViolations('<section><h1>Headline</h1></section>', { headline: true }), []);
  assert.deepEqual(rules(publicTemplateViolations('<section><h2>No headline</h2></section>', { headline: true })), [
    'public-h1',
  ]);
  assert.deepEqual(rules(publicTemplateViolations('<h1>One</h1><h1>Two</h1>', { headline: true })), ['public-h1']);
  assert.deepEqual(rules(publicTemplateViolations('<section>\n<h1 id="x">A section</h1></section>')), ['public-h1']);
  assert.deepEqual(publicTemplateViolations('<h2>Pricing</h2><!-- <h1>old</h1> -->'), []);
});

test("public-control: a public page's buttons are the library's", () => {
  assert.deepEqual(rules(publicTemplateViolations('<button type="button" class="pause">Pause</button>')), [
    'public-control',
  ]);
  assert.deepEqual(
    publicTemplateViolations(
      '<button type="button" pcButton variant="text">Compare</button><a pcButton routerLink="/sign-up">Start</a>',
    ),
    [],
  );
  assert.deepEqual(rules(publicTemplateViolations('<button type="button" pcButtonish>x</button>')), ['public-control']);
});

test('public-image: a public picture binds its alt, width and height, however it writes them', () => {
  assert.deepEqual(rules(publicTemplateViolations('<img src="a.jpg" alt="A tray" width="4" height="3">')), []);
  assert.deepEqual(
    publicTemplateViolations('<img [attr.src]="src()" [attr.alt]="alt" [attr.width]="w" [attr.height]="h" />'),
    [],
  );
  assert.deepEqual(publicTemplateViolations('<img [src]="s" alt="" [width]="w" [height]="h">'), []);
  const missing = publicTemplateViolations('<p>x</p>\n<img src="a.jpg" alt="A tray">');
  assert.deepEqual(rules(missing), ['public-image']);
  assert.equal(missing[0].line, 2);
  assert.match(missing[0].what, /width, height/);
  assert.deepEqual(rules(publicTemplateViolations('<img src="a.jpg" width="4" height="3">')), ['public-image']);
  // A word that merely contains the attribute's name is not the attribute.
  assert.deepEqual(rules(publicTemplateViolations('<img src="a.jpg" data-alt="x" width="4" height="3">')), [
    'public-image',
  ]);
});

test('badge: a feature draws no tag or verified badge of its own', () => {
  assert.deepEqual(rules(stylesheetViolations('.tag { padding: 0 0.5rem; }')), ['badge']);
  assert.deepEqual(rules(stylesheetViolations('.recipe .badge-tested { color: red; }')), ['badge']);
  assert.deepEqual(stylesheetViolations('.tagline { font-size: 1rem; }'), []);
});

test("kitchen-part: a feature redraws none of PantryCooks' own parts", () => {
  for (const name of [
    'pantry-status',
    'segmented',
    'switch',
    'timer-btn',
    'stars',
    'token',
    'check-row',
    'list-item',
    'aisle',
    'plan-day',
    'count-badge',
    'avatar',
    'recipe-card',
    'pantry-match',
    'match-bar',
  ]) {
    assert.deepEqual(rules(stylesheetViolations(`.${name} { display: flex; }`)), ['kitchen-part'], name);
  }
  assert.deepEqual(rules(stylesheetViolations('.pill[aria-pressed="true"] { color: red; }')), ['chip']);
  // A name that only starts like one of them is the feature's own.
  assert.deepEqual(stylesheetViolations('.switchboard, .tokens-used, .avatar-list-heading { display: block; }'), []);
});

test("public-h1 and public-control: a page head is a page's h1, and a chip is the library's", () => {
  assert.deepEqual(publicTemplateViolations('<pc-page-head heading="Recipes" />', { headline: true }), []);
  assert.deepEqual(rules(publicTemplateViolations('<pc-page-head heading="A" /><h1>B</h1>', { headline: true })), [
    'public-h1',
  ]);
  assert.deepEqual(
    publicTemplateViolations('<div pcChipGroup label="Time"><button type="button" pcChip>Under 30 min</button></div>'),
    [],
  );
});

test('ad-slot: an ad is one part, on two pages, inside nothing, and at most two of them', () => {
  const slot = '<pc-ad-slot [slot]="s" />';
  const page = (html) => rules(adViolations(html, { mayPlace: true }));
  assert.deepEqual(page(`<div class="main">${slot}<pc-topic-card>x</pc-topic-card>${slot}</div>`), []);
  assert.deepEqual(page(slot.repeat(3)), ['ad-slot']);
  assert.deepEqual(page(`<article class="recipe"><div class="layout"><div class="main">${slot}</div></div></article>`), []);
  for (const around of ['pc-sheet', 'pc-topic-card', 'ol', 'ul', 'aside', 'section', 'div'])
    assert.deepEqual(page(`<${around}>${slot}</${around}>`), ['ad-slot'], around);
  // One in the template, as many as there are steps on the page; and one after such a list is one.
  assert.deepEqual(page(`@for (step of steps; track step.id) { {{ step.text }} @if (step.last) { ${slot} } }`), ['ad-slot']);
  assert.deepEqual(page(`@for (step of steps; track step.id) { <p>{{ step.text }}</p> } @if (ad(); as s) { ${slot} }`), []);
  assert.deepEqual(rules(scriptViolations(`const f = document.createElement('iframe');`)), ['ad-slot']);
  // Cook mode, a feature, any other page.
  assert.deepEqual(rules(adViolations(slot)), ['ad-slot']);
  assert.deepEqual(page('<iframe src="https://x.example"></iframe>'), ['ad-slot']);
  assert.deepEqual(adViolations('<!-- an <iframe> is the ad part\'s --><p>x</p>'), []);
});

test('affiliate-link: only the part that discloses a paid link draws one', () => {
  assert.deepEqual(rules(affiliateViolations('<a href="https://a.example" rel="sponsored nofollow">Pot</a>')), [
    'affiliate-link',
  ]);
  assert.deepEqual(rules(affiliateViolations(`<a [attr.rel]="'nofollow'" rel='nofollow sponsored'>Pot</a>`)), [
    'affiliate-link',
  ]);
  // Bound to a string of its own, whose quotes sit inside the attribute's.
  assert.deepEqual(rules(affiliateViolations(`<a [attr.rel]="'sponsored nofollow'">Pot</a>`)), ['affiliate-link']);
  assert.deepEqual(rules(affiliateViolations('<span>Affiliate link, Amazon</span>')), ['affiliate-link']);
  assert.deepEqual(affiliateViolations('<a rel="nofollow noopener">Site</a><a routerLink="/x">Affiliate links</a>'), []);
  assert.deepEqual(affiliateViolations('<p>An affiliate link says so beside it.</p>'), []);
});

test('every exemption names a real rule and says why', () => {
  for (const exemption of EXEMPTIONS) {
    assert.ok(exemption.rule in RULES, `${exemption.file}: unknown rule ${exemption.rule}`);
    assert.ok(exemption.reason.trim().length > 20, `${exemption.file} [${exemption.rule}] needs a reason`);
    assert.match(
      exemption.file,
      /^src\/app\/[^\\]+$/,
      `${exemption.file} is relative to src/web, with forward slashes`,
    );
  }
});
