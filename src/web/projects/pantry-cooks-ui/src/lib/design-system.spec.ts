import { DOCUMENT, NgTemplateOutlet } from '@angular/common';
import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';

import { PcBadgeComponent } from './components/badge.component';
import { PcButtonComponent } from './components/button.component';
import { PcCardComponent } from './components/card.component';
import { PcCheckboxComponent } from './components/checkbox.component';
import { PcChoiceGroupComponent } from './components/choice-group.component';
import { PcFieldComponent } from './components/field.component';
import { PcNoticeComponent } from './components/notice.component';
import { PcProgressComponent } from './components/progress.component';
import { PcSearchFieldComponent } from './components/toolbar-field.component';
import { PcThemeService } from './theme.service';

type Channels = readonly [number, number, number];

/** A token's colour as channels plus alpha, resolved by the browser rather than by a parser of our own: a
 *  custom property's computed value keeps whatever was written in it, `color-mix()` and all, so measuring the
 *  text would mean reimplementing colour interpolation. Setting it as a real `color` and reading it back gets
 *  the browser's own answer, which is how a ring that someone makes translucent again is still measurable. */
function parseColor(value: string): { channels: Channels; alpha: number } {
  const probe = document.createElement('span');
  probe.style.color = value;
  document.body.appendChild(probe);
  const resolved = getComputedStyle(probe).color;
  probe.remove();

  const rgb = /^rgba?\(([^)]*)\)$/i.exec(resolved);
  if (rgb) {
    const [r, g, b, a] = rgb[1]
      .split(/[\s,/]+/)
      .filter(Boolean)
      .map(Number);
    return { channels: [r, g, b], alpha: a ?? 1 };
  }

  // color-mix() in sRGB comes back in this form, with channels as fractions.
  const srgb = /^color\(srgb ([^)]*)\)$/i.exec(resolved);
  if (srgb) {
    const [r, g, b, a] = srgb[1]
      .split(/[\s/]+/)
      .filter(Boolean)
      .map(Number);
    return { channels: [r * 255, g * 255, b * 255], alpha: a ?? 1 };
  }

  throw new Error(`cannot measure the contrast of "${value}": the browser resolved it to "${resolved}"`);
}

function relativeLuminance([r, g, b]: Channels): number {
  const linear = (c: number) => (c / 255 <= 0.03928 ? c / 255 / 12.92 : ((c / 255 + 0.055) / 1.055) ** 2.4);
  return 0.2126 * linear(r) + 0.7152 * linear(g) + 0.0722 * linear(b);
}

function contrastRatio(colorA: string, colorB: string): number {
  const [lighter, darker] = [colorA, colorB]
    .map((color) => relativeLuminance(parseColor(color).channels))
    .sort((a, b) => b - a);
  return (lighter + 0.05) / (darker + 0.05);
}

/** What a ring actually measures where it is drawn: composited over the surface under it first, because a
 *  translucent ring borrows that surface's lightness and so has no contrast of its own to report. */
function ringContrast(ring: string, surface: string): number {
  const { channels: ink, alpha } = parseColor(ring);
  const { channels: under } = parseColor(surface);
  const painted: Channels = [
    ink[0] * alpha + under[0] * (1 - alpha),
    ink[1] * alpha + under[1] * (1 - alpha),
    ink[2] * alpha + under[2] * (1 - alpha),
  ];
  const [lighter, darker] = [relativeLuminance(painted), relativeLuminance(under)].sort((a, b) => b - a);
  return (lighter + 0.05) / (darker + 0.05);
}

function readTokens(theme: 'light' | 'dark', names: string[]): Record<string, string> {
  const probe = document.createElement('div');
  probe.setAttribute('data-pc-theme', theme);
  document.body.appendChild(probe);
  const computed = getComputedStyle(probe);
  const values = Object.fromEntries(names.map((name) => [name, computed.getPropertyValue(name).trim()]));
  probe.remove();
  return values;
}

/** A field the form has refused, which draws its own ring as a box-shadow rather than the global outline. */
@Component({
  standalone: true,
  imports: [PcFieldComponent],
  template: `
    <pc-field label="Publish date" forId="ring-invalid" error="Choose a date at least one hour from now.">
      <input id="ring-invalid" type="text" />
    </pc-field>
  `,
})
class RefusedFieldHostComponent {}

/** The logo's four accents, which are also the four area tones (Pantry, Shopping list, Meal plan, Cook mode). */
const ACCENTS = ['basil', 'orange', 'amber', 'tomato'] as const;

/** The four pantry statuses, each a fixed token family used by every match chip, banner and bar. */
const PANTRY_STATUSES = ['have', 'low', 'missing', 'always'] as const;

/** Every surface a piece of text or a control can sit on. */
const SURFACES = ['--pc-bg', '--pc-surface', '--pc-surface-subtle', '--pc-surface-raised', '--pc-field-bg'];

/** The controls that draw their own edge, once on the page and once in a card. */
@Component({
  standalone: true,
  imports: [
    NgTemplateOutlet,
    PcCardComponent,
    PcCheckboxComponent,
    PcChoiceGroupComponent,
    PcButtonComponent,
    PcSearchFieldComponent,
  ],
  template: `
    <ng-template #controls let-id="id">
      <pc-checkbox label="Keep screen awake" [inputId]="id + '-check'" />
      <pc-choice-group
        label="Measurements"
        [idPrefix]="id + '-'"
        [options]="[{ value: 'metric', label: 'Metric' }]"
        [value]="[]"
      />
      <button pcButton variant="secondary" type="button">Print</button>
      <pc-search-field label="Search recipes"><input type="search" /></pc-search-field>
    </ng-template>
    <div class="on-page"><ng-container *ngTemplateOutlet="controls; context: { id: 'page' }" /></div>
    <pc-card><ng-container *ngTemplateOutlet="controls; context: { id: 'card' }" /></pc-card>
  `,
})
class DrawnControlsHostComponent {}

/** What sits on the soft fill inside a card: a picked answer with its hint, a success notice and a success badge. */
@Component({
  standalone: true,
  imports: [PcCardComponent, PcChoiceGroupComponent, PcNoticeComponent, PcBadgeComponent],
  template: `
    <pc-card>
      <pc-choice-group
        label="Measurements"
        idPrefix="soft-"
        [options]="[
          { value: 'us', label: 'US customary', hint: 'Cups, tablespoons, ounces and pounds' },
          { value: 'metric', label: 'Metric' },
        ]"
        [value]="['us']"
      />
      <pc-notice tone="success">Saved.</pc-notice>
      <pc-badge tone="success">Ready</pc-badge>
    </pc-card>
  `,
})
class SoftFillInCardHostComponent {}

/** What a featured card carries: ink, muted ink, and a teal link or text button. */
@Component({
  standalone: true,
  imports: [PcCardComponent],
  template: `
    <pc-card featured>
      <p class="ink" style="color: var(--pc-text)">Due today</p>
      <p class="muted" style="color: var(--pc-text-muted)">At 6pm</p>
      <a class="link" href="#" style="color: var(--pc-primary-text)">See the whole day</a>
    </pc-card>
  `,
})
class FeaturedCardHostComponent {}

/** A busy button whose consumer keeps it focusable with a static `aria-disabled`, which `busy` must not strip. */
@Component({
  standalone: true,
  imports: [PcButtonComponent],
  template: `<button pcButton type="button" aria-disabled="true" [busy]="busy()">Save</button>`,
})
class BusyButtonHostComponent {
  readonly busy = signal(false);
}

describe('PantryCooks UI library', () => {
  it('applies the configured button variant and size', async () => {
    await TestBed.configureTestingModule({ imports: [PcButtonComponent] }).compileComponents();

    const fixture = TestBed.createComponent(PcButtonComponent);
    fixture.componentRef.setInput('variant', 'secondary');
    fixture.componentRef.setInput('size', 'lg');
    fixture.detectChanges();

    const button = fixture.nativeElement as HTMLButtonElement;
    expect(button.classList).toContain('pc-button--secondary');
    expect(button.classList).toContain('pc-button--lg');
  });

  it('says a button is busy while its action is in flight, and leaves its disabled state to the consumer', () => {
    const fixture = TestBed.createComponent(BusyButtonHostComponent);
    fixture.detectChanges();

    const button = fixture.nativeElement.querySelector('button') as HTMLButtonElement;
    expect(button.hasAttribute('aria-busy')).toBeFalse();
    expect(button.getAttribute('aria-disabled')).toBe('true');

    fixture.componentInstance.busy.set(true);
    fixture.detectChanges();
    expect(button.getAttribute('aria-busy')).toBe('true');
    expect(button.getAttribute('aria-disabled')).toBe('true');
    expect(button.disabled).toBeFalse();

    fixture.componentInstance.busy.set(false);
    fixture.detectChanges();
    expect(button.hasAttribute('aria-busy')).toBeFalse();
  });

  it('draws the spinner before the label while busy, at the label size and at full strength', () => {
    const fixture = TestBed.createComponent(BusyButtonHostComponent);
    document.body.appendChild(fixture.nativeElement);
    fixture.detectChanges();

    const button = fixture.nativeElement.querySelector('button') as HTMLButtonElement;
    expect(button.querySelector('pc-spinner')).toBeNull();

    fixture.componentInstance.busy.set(true);
    fixture.detectChanges();
    const spinner = button.querySelector('pc-spinner') as HTMLElement;
    expect(spinner).not.toBeNull();
    expect(button.firstElementChild).toBe(spinner);
    expect(spinner.getBoundingClientRect().height).toBeCloseTo(parseFloat(getComputedStyle(button).fontSize), 0);
    expect(button.textContent?.trim()).toBe('Save');
    // `aria-disabled` fades a button that will not act; a busy one is acting, so it keeps its strength.
    expect(getComputedStyle(button).opacity).toBe('1');

    fixture.componentInstance.busy.set(false);
    fixture.detectChanges();
    expect(button.querySelector('pc-spinner')).toBeNull();
    expect(getComputedStyle(button).opacity).toBe('0.52');
    fixture.nativeElement.remove();
  });

  it('clamps progress values to the accessible zero-to-one-hundred range', async () => {
    await TestBed.configureTestingModule({ imports: [PcProgressComponent] }).compileComponents();

    const fixture = TestBed.createComponent(PcProgressComponent);
    fixture.componentRef.setInput('value', 140);
    fixture.detectChanges();

    const progress = fixture.nativeElement.querySelector('[role="progressbar"]') as HTMLElement;
    expect(progress.getAttribute('aria-valuenow')).toBe('100');
  });

  it('toggles the documentElement data-pc-theme attribute and persists the choice', () => {
    const service = TestBed.inject(PcThemeService);
    const document = TestBed.inject(DOCUMENT);

    service.set('light');
    expect(document.documentElement.dataset['pcTheme']).toBe('light');

    service.toggle();
    expect(document.documentElement.dataset['pcTheme']).toBe('dark');
    expect(document.defaultView?.localStorage.getItem('pantry-cooks-theme')).toBe('dark');
  });
});

describe('PantryCooks design tokens', () => {
  it('keeps the z-index scale ordered topbar < sidebar < overlay < modal', () => {
    const {
      '--pc-z-topbar': topbar,
      '--pc-z-sidebar': sidebar,
      '--pc-z-overlay': overlay,
      '--pc-z-modal': modal,
    } = readTokens('light', ['--pc-z-topbar', '--pc-z-sidebar', '--pc-z-overlay', '--pc-z-modal']);

    expect(Number(topbar)).toBeLessThan(Number(sidebar));
    expect(Number(sidebar)).toBeLessThan(Number(overlay));
    expect(Number(overlay)).toBeLessThan(Number(modal));
  });

  for (const theme of ['light', 'dark'] as const) {
    // Every ink on every surface it can sit on: the page, a sheet, the two tinted surfaces and a field. CreatorPantry's
    // review found faint text at 3.80:1 on the dark raised surface because only two of these pairs were measured.
    it(`reads every ink at 4.5:1 on every surface in the ${theme} theme`, () => {
      const inks = [
        '--pc-text',
        '--pc-text-muted',
        '--pc-text-faint',
        '--pc-primary-text',
        '--pc-orange-text',
        '--pc-amber-text',
        '--pc-basil-text',
        '--pc-tomato-text',
        '--pc-status-have-text',
        '--pc-status-low-text',
        '--pc-status-missing-text',
        '--pc-status-always-text',
        '--pc-danger',
      ];
      const tokens = readTokens(theme, [...inks, ...SURFACES]);
      for (const ink of inks) {
        for (const surface of SURFACES) {
          expect(contrastRatio(tokens[ink], tokens[surface]))
            .withContext(`${ink} ${tokens[ink]} on ${surface} ${tokens[surface]}`)
            .toBeGreaterThanOrEqual(4.5);
        }
      }
    });

    it(`meets WCAG AA (4.5:1) for text-on-accent pairs in the ${theme} theme`, () => {
      const tokens = readTokens(theme, [
        '--pc-primary',
        '--pc-primary-soft',
        '--pc-primary-text',
        '--pc-primary-ink',
        ...ACCENTS.flatMap((accent) => [
          `--pc-${accent}`,
          `--pc-${accent}-soft`,
          `--pc-${accent}-text`,
          `--pc-${accent}-on`,
        ]),
        ...PANTRY_STATUSES.flatMap((status) => [`--pc-status-${status}-soft`, `--pc-status-${status}-text`]),
        '--pc-danger',
        '--pc-danger-soft',
        '--pc-ink-on-accent',
        '--pc-text',
      ]);
      const holds = (fg: string, bg: string) =>
        expect(contrastRatio(tokens[fg], tokens[bg])).withContext(`${fg} on ${bg}`).toBeGreaterThanOrEqual(4.5);

      // Each accent as text on its own tint (a badge, a chip, a notice) and its ink on its own fill (a button, a
      // count badge, a timer). Amber takes dark ink in both themes: white on amber is 2.0:1.
      for (const accent of ACCENTS) {
        holds(`--pc-${accent}-text`, `--pc-${accent}-soft`);
        holds(`--pc-${accent}-on`, `--pc-${accent}`);
      }
      // A pantry status chip: its word on its own tint, for all four (have, low, missing, always).
      for (const status of PANTRY_STATUSES) holds(`--pc-status-${status}-text`, `--pc-status-${status}-soft`);
      holds('--pc-ink-on-accent', '--pc-danger');
      holds('--pc-primary-text', '--pc-primary-soft');
      holds('--pc-primary-ink', '--pc-primary');
      holds('--pc-danger', '--pc-danger-soft');
      holds('--pc-text', '--pc-danger-soft');
    });

    // WCAG 1.4.11: a control's boundary is what tells a cook where to type or pick, so --pc-border-control
    // holds 3:1 against every surface a control can sit on and against a field's own fill.
    it(`edges a control at 3:1 or better on every surface in the ${theme} theme`, () => {
      const tokens = readTokens(theme, ['--pc-border-control', ...SURFACES]);
      for (const surface of SURFACES) {
        expect(contrastRatio(tokens['--pc-border-control'], tokens[surface]))
          .withContext(`--pc-border-control ${tokens['--pc-border-control']} on ${surface} ${tokens[surface]}`)
          .toBeGreaterThanOrEqual(3);
      }
    });

    // And as the controls actually paint it, on the page and inside a card: a checkbox's box, a radio's mark, a
    // secondary button and a toolbar's search box were each edged in a hairline at 1.2–1.8:1 until CreatorPantry measured them.
    it(`paints every drawn control's edge at 3:1 on the page and in a card in the ${theme} theme`, async () => {
      await TestBed.configureTestingModule({ imports: [DrawnControlsHostComponent] }).compileComponents();
      const page = document.createElement('div');
      page.setAttribute('data-pc-theme', theme);
      page.style.background = 'var(--pc-bg)';
      document.body.appendChild(page);
      const fixture = TestBed.createComponent(DrawnControlsHostComponent);
      page.appendChild(fixture.nativeElement);
      fixture.detectChanges();

      for (const backdrop of [page, fixture.nativeElement.querySelector('pc-card') as HTMLElement]) {
        const under = getComputedStyle(backdrop).backgroundColor;
        const scope = backdrop === page ? fixture.nativeElement.querySelector('.on-page')! : backdrop;
        const edges: Record<string, Element> = {
          'checkbox box': scope.querySelector('pc-checkbox .box')!,
          'radio mark': scope.querySelector('pc-choice-group .mark')!,
          'secondary button': scope.querySelector('button[pcButton]')!,
          'search box': scope.querySelector('pc-search-field input')!,
        };
        for (const [control, element] of Object.entries(edges)) {
          const edge = getComputedStyle(element).borderTopColor;
          expect(contrastRatio(edge, under))
            .withContext(`${control} ${edge} on ${under} (${backdrop === page ? 'page' : 'card'})`)
            .toBeGreaterThanOrEqual(3);
        }
      }

      page.remove();
    });

    // WCAG 1.4.11 again, and for the same reason: the ring is the only thing that says which control the
    // keyboard is on, so it holds 3:1 against every surface it can be drawn over. It is opaque because of
    // this test — mixed with transparent it borrowed the lightness under it and measured 1.66:1 on the light
    // page and 2.40:1 on the dark one. A soft fruit tint is in the list because a badge, a chip and a
    // quick-action card are all drawn on one.
    it(`draws a focus ring at 3:1 or better on every surface in the ${theme} theme`, () => {
      const surfaces = [
        '--pc-bg',
        '--pc-surface',
        '--pc-surface-subtle',
        '--pc-surface-raised',
        '--pc-field-bg',
        '--pc-primary-soft',
        ...ACCENTS.map((accent) => `--pc-${accent}-soft`),
        '--pc-danger-soft',
      ];
      const tokens = readTokens(theme, ['--pc-focus', ...surfaces]);

      for (const surface of surfaces) {
        expect(ringContrast(tokens['--pc-focus'], tokens[surface]))
          .withContext(`${tokens['--pc-focus']} on ${surface} (${tokens[surface]})`)
          .toBeGreaterThanOrEqual(3);
      }
    });
  }

  // A refused field replaces the global outline with a ring of its own, so it is the one indicator the token
  // test above cannot see. It drew a 28% danger tint until this was measured, which was the worst ring in the
  // system on the one field the form had just refused.
  for (const theme of ['light', 'dark'] as const) {
    it(`draws the ring on a refused field at 3:1 or better in the ${theme} theme`, async () => {
      await TestBed.configureTestingModule({ imports: [RefusedFieldHostComponent] }).compileComponents();
      const page = document.createElement('div');
      page.setAttribute('data-pc-theme', theme);
      document.body.appendChild(page);

      const fixture = TestBed.createComponent(RefusedFieldHostComponent);
      page.appendChild(fixture.nativeElement);
      fixture.detectChanges();

      const input = fixture.nativeElement.querySelector('#ring-invalid') as HTMLInputElement;
      input.focus();

      // "rgb(31, 122, 68) 0px 0px 0px 4px" — the colour is the function in front of the offsets.
      const shadow = getComputedStyle(input).boxShadow;
      const ring = /^(rgba?\([^)]*\)|color\([^)]*\)|#[\da-f]{3,8})/i.exec(shadow)?.[1];
      expect(ring).withContext(`no ring in box-shadow "${shadow}"`).toBeTruthy();
      expect(ringContrast(ring!, getComputedStyle(input).backgroundColor))
        .withContext(`${ring} on the field's fill`)
        .toBeGreaterThanOrEqual(3);

      page.remove();
    });
  }

  describe('primary as text', () => {
    for (const theme of ['light', 'dark'] as const) {
      it(`reads at 4.5:1 on the ${theme} theme's surface`, () => {
        const tokens = readTokens(theme, ['--pc-primary-text', '--pc-surface', '--pc-surface-subtle']);

        expect(contrastRatio(tokens['--pc-primary-text'], tokens['--pc-surface'])).toBeGreaterThanOrEqual(4.5);
        expect(contrastRatio(tokens['--pc-primary-text'], tokens['--pc-surface-subtle'])).toBeGreaterThanOrEqual(4.5);
      });
    }
  });

  // Inside a card. The dark card was parchment and re-declared its own ink, ring and fills; every accent,
  // the danger text and the tone tokens failed on it. It now re-declares nothing, so everything is
  // measured against the card as the browser paints it, inside an untoned frame and inside each toned one, the
  // way a page holds it. A colour moved on either side — a card that turns light again, a token that drifts —
  // fails here.
  describe('inside a card', () => {
    const accents = ACCENTS.map((accent) => `--pc-${accent}-text`);
    for (const theme of ['light', 'dark'] as const) {
      for (const tone of [null, ...ACCENTS] as const) {
        it(`reads at the page's ratios ${tone ? `in a ${tone} tool` : 'on an untoned page'} in the ${theme} theme`, async () => {
          await TestBed.configureTestingModule({ imports: [PcCardComponent] }).compileComponents();
          const page = document.createElement('div');
          page.setAttribute('data-pc-theme', theme);
          const frame = document.createElement('div');
          if (tone) frame.setAttribute('data-pc-tone', tone);
          page.appendChild(frame);
          document.body.appendChild(page);
          const fixture = TestBed.createComponent(PcCardComponent);
          frame.appendChild(fixture.nativeElement);
          fixture.detectChanges();

          const card = getComputedStyle(fixture.nativeElement as HTMLElement);
          const read = (name: string) => card.getPropertyValue(name).trim();
          const fill = card.backgroundColor;
          const holds = (fg: string, bg: string, floor: number, what: string) =>
            expect(contrastRatio(fg, bg)).withContext(`${what}: ${fg} on ${bg}`).toBeGreaterThanOrEqual(floor);

          // The tone, whichever it is: as text on everything in a card, and its ink on its own fill.
          for (const under of [
            fill,
            read('--pc-surface-subtle'),
            read('--pc-surface-raised'),
            read('--pc-field-bg'),
            read('--pc-tone-soft'),
          ]) {
            holds(read('--pc-tone-text'), under, 4.5, '--pc-tone-text');
          }
          holds(read('--pc-tone-on'), read('--pc-tone'), 4.5, '--pc-tone-on on --pc-tone');

          if (!tone) {
            for (const ink of ['--pc-text', '--pc-text-muted', '--pc-text-faint', '--pc-primary-text', ...accents])
              holds(read(ink), fill, 4.5, ink);
            holds(read('--pc-text-muted'), read('--pc-surface-subtle'), 4.5, '--pc-text-muted on subtle');
            for (const under of [fill, read('--pc-surface-subtle'), read('--pc-field-bg')]) {
              expect(ringContrast(read('--pc-focus'), under))
                .withContext(`ring on ${under}`)
                .toBeGreaterThanOrEqual(3);
            }
            holds(read('--pc-border-control'), read('--pc-field-bg'), 3, 'field edge on its fill');
            holds(read('--pc-border-control'), fill, 3, 'field edge on the card');
            // A field's error, and the banner and summary that sit on the danger tint.
            holds(read('--pc-danger'), fill, 4.5, 'error text');
            holds(read('--pc-text'), read('--pc-danger-soft'), 4.5, 'ink on the danger tint');
            holds(read('--pc-danger'), read('--pc-danger-soft'), 4.5, 'danger on the danger tint');
          }

          page.remove();
        });
      }
    }

    // The dark card is a charcoal sheet, so it is told from the page by its edge, not its fill (1.14:1).
    it('edges a dark card off the page, and stays a dark sheet', async () => {
      await TestBed.configureTestingModule({ imports: [PcCardComponent] }).compileComponents();
      const page = document.createElement('div');
      page.setAttribute('data-pc-theme', 'dark');
      document.body.appendChild(page);
      const fixture = TestBed.createComponent(PcCardComponent);
      page.appendChild(fixture.nativeElement);
      fixture.detectChanges();

      const card = getComputedStyle(fixture.nativeElement as HTMLElement);
      const pageBg = getComputedStyle(page).getPropertyValue('--pc-bg').trim();
      expect(contrastRatio(card.borderTopColor, pageBg)).toBeGreaterThanOrEqual(1.5);
      expect(contrastRatio(card.backgroundColor, pageBg)).toBeLessThan(1.5);

      page.remove();
    });
  });

  // A tool's tone is read where the route sets it, so it is measured that way: a toned element inside a
  // themed one. No tone is the primary, and has to hold to the same pairs as the four that replace it.
  describe('tool tones', () => {
    const surfaces = ['--pc-bg', '--pc-surface', '--pc-surface-subtle', '--pc-surface-raised', '--pc-field-bg'];
    for (const theme of ['light', 'dark'] as const) {
      for (const tone of [null, ...ACCENTS] as const) {
        it(`${tone ?? 'no tone'} reads at 4.5:1 as text and under its own ink in the ${theme} theme`, () => {
          const page = document.createElement('div');
          page.setAttribute('data-pc-theme', theme);
          const frame = document.createElement('div');
          if (tone) frame.setAttribute('data-pc-tone', tone);
          page.appendChild(frame);
          document.body.appendChild(page);
          const computed = getComputedStyle(frame);
          const read = (name: string) => computed.getPropertyValue(name).trim();

          for (const under of [...surfaces, '--pc-tone-soft']) {
            expect(contrastRatio(read('--pc-tone-text'), read(under)))
              .withContext(`--pc-tone-text ${read('--pc-tone-text')} on ${under} ${read(under)}`)
              .toBeGreaterThanOrEqual(4.5);
          }
          expect(contrastRatio(read('--pc-tone-on'), read('--pc-tone')))
            .withContext(`--pc-tone-on ${read('--pc-tone-on')} on --pc-tone ${read('--pc-tone')}`)
            .toBeGreaterThanOrEqual(4.5);

          page.remove();
        });

        // A media card's panel: the tool's tint on a toned page and the neutral subtle surface on an untoned
        // one, never the primary's, which would put the action colour on a card that has no picture.
        it(`gives ${tone ?? 'no tone'} a picture panel whose drawing stands off it in the ${theme} theme`, () => {
          const page = document.createElement('div');
          page.setAttribute('data-pc-theme', theme);
          const frame = document.createElement('div');
          if (tone) frame.setAttribute('data-pc-tone', tone);
          page.appendChild(frame);
          document.body.appendChild(page);
          const computed = getComputedStyle(frame);
          const read = (name: string) => computed.getPropertyValue(name).trim();

          expect(read('--pc-tone-panel')).toBe(read(tone ? '--pc-tone-soft' : '--pc-surface-subtle'));
          expect(read('--pc-tone-panel-ink')).toBe(read(tone ? '--pc-tone-text' : '--pc-text-muted'));
          if (!tone) expect(read('--pc-tone-panel')).not.toBe(read('--pc-primary-soft'));
          // Decorative, so 3:1 (a graphic's bar) rather than text's, and met with room to spare.
          expect(contrastRatio(read('--pc-tone-panel-ink'), read('--pc-tone-panel')))
            .withContext(
              `--pc-tone-panel-ink ${read('--pc-tone-panel-ink')} on --pc-tone-panel ${read('--pc-tone-panel')}`,
            )
            .toBeGreaterThanOrEqual(3);

          page.remove();
        });
      }

      // Decorative, so not held to a text ratio, but a skeleton nobody can see is a blank page with extra steps.
      it(`draws a skeleton that stands off the page and the sheet in the ${theme} theme`, () => {
        const tokens = readTokens(theme, ['--pc-skeleton-base', '--pc-bg', '--pc-surface']);
        expect(contrastRatio(tokens['--pc-skeleton-base'], tokens['--pc-bg'])).toBeGreaterThanOrEqual(1.15);
        expect(contrastRatio(tokens['--pc-skeleton-base'], tokens['--pc-surface'])).toBeGreaterThanOrEqual(1.15);
      });
    }
  });

  // The featured card's fill is the tool's tint mixed with the sheet. On the pure tint a link measured
  // 4.41:1 in CreatorPantry, where this came from, so every tone is measured as painted, in both themes.
  describe('the featured card', () => {
    for (const theme of ['light', 'dark'] as const) {
      for (const tone of [null, ...ACCENTS] as const) {
        it(`carries ink, muted ink and a teal link at 4.5:1 ${tone ? `in a ${tone} tool` : 'untoned'} in the ${theme} theme`, async () => {
          await TestBed.configureTestingModule({ imports: [FeaturedCardHostComponent] }).compileComponents();
          const page = document.createElement('div');
          page.setAttribute('data-pc-theme', theme);
          const frame = document.createElement('div');
          if (tone) frame.setAttribute('data-pc-tone', tone);
          page.appendChild(frame);
          document.body.appendChild(page);

          const fixture = TestBed.createComponent(FeaturedCardHostComponent);
          frame.appendChild(fixture.nativeElement);
          fixture.detectChanges();
          const root = fixture.nativeElement as HTMLElement;
          const card = root.querySelector('pc-card')!;
          const fill = getComputedStyle(card).backgroundColor;

          for (const part of ['ink', 'muted', 'link']) {
            const text = getComputedStyle(root.querySelector(`.${part}`)!).color;
            expect(contrastRatio(text, fill)).withContext(`${part}: ${text} on ${fill}`).toBeGreaterThanOrEqual(4.5);
          }
          // Tinted, not the plain sheet, and edged in the tool's colour: one that looked like every other card would
          // feature nothing. Probes resolve the tokens to the same form the card's computed colours are in.
          const probe = document.createElement('span');
          probe.style.backgroundColor = 'var(--pc-surface)';
          probe.style.color = 'var(--pc-tone)';
          frame.appendChild(probe);
          expect(fill).not.toBe(getComputedStyle(probe).backgroundColor);
          expect(getComputedStyle(card).borderTopColor).toBe(getComputedStyle(probe).color);

          page.remove();
        });
      }
    }
  });

  // A picked answer inside the old parchment card was 1.35:1 in the dark theme (in CreatorPantry:
  // Long-form). Measured as painted, on the parts themselves, in both themes, so a fill or a text colour moved on
  // either side fails here.
  describe('the soft fill inside a card', () => {
    for (const theme of ['light', 'dark'] as const) {
      it(`carries its text at 4.5:1 in the ${theme} theme`, async () => {
        await TestBed.configureTestingModule({ imports: [SoftFillInCardHostComponent] }).compileComponents();
        const page = document.createElement('div');
        page.setAttribute('data-pc-theme', theme);
        document.body.appendChild(page);

        const fixture = TestBed.createComponent(SoftFillInCardHostComponent);
        page.appendChild(fixture.nativeElement);
        fixture.detectChanges();
        const root = fixture.nativeElement as HTMLElement;
        const pair = (text: Element, fill: Element): [string, string] => [
          getComputedStyle(text).color,
          getComputedStyle(fill).backgroundColor,
        ];

        const tile = root.querySelector('#soft-us')!.closest('label')!;
        const pairs: Record<string, [string, string]> = {
          'picked answer': pair(tile.querySelector('.label')!, tile),
          'picked answer hint': pair(tile.querySelector('.hint')!, tile),
          'success notice': pair(root.querySelector('pc-notice .body')!, root.querySelector('pc-notice')!),
          'success badge': pair(root.querySelector('pc-badge')!, root.querySelector('pc-badge')!),
        };
        for (const [part, [text, fill]] of Object.entries(pairs)) {
          expect(contrastRatio(text, fill)).withContext(`${part}: ${text} on ${fill}`).toBeGreaterThanOrEqual(4.5);
        }
        // The picked edge is what tells the chosen tile from the others, so it clears 3:1 against the card.
        expect(
          contrastRatio(
            getComputedStyle(tile).borderTopColor,
            getComputedStyle(root.querySelector('pc-card')!).backgroundColor,
          ),
        )
          .withContext('picked edge on the card')
          .toBeGreaterThanOrEqual(3);

        page.remove();
      });
    }
  });
});
