import { ChangeDetectionStrategy, Component, input } from '@angular/core';

let pcFormSectionUid = 0;

/**
 * One named part of a form: a heading, an optional sentence under it, an optional problem the server reported
 * about the whole part, and the fields a consumer projects into it.
 *
 * **Why this is a component and not a page's own CSS.** The recipe editor grew this shape first — heading,
 * intro, server sentence, stacked fields, one reading measure — and every form written after it either copied
 * the rules or drifted from them. Here they are declared once, so "the recipe form" is the design system's
 * form rather than one feature's.
 *
 * **What it owns for accessibility.** The section names itself from its own heading, and when a `problem` is
 * showing the section is described by it — so a form that moves focus here on a refusal reads the heading and
 * then the reason. `tabindex="-1"` makes that focus possible; it is never in the tab order. A consumer that
 * wants to reach the section by id (to scroll or focus it) supplies {@link sectionId}.
 *
 * **What it does not own.** Which control goes in which section, and when a section is showing at all. It also
 * caps only the fields projected directly into it: a nested component's own fields are that component's
 * business, which is why the measure rule below stops at a direct child.
 */
/** The headings a form section may be. The same set a topic card offers, and for the same reason. */
export type PcFormSectionHeadingLevel = 2 | 3 | 4;

@Component({
  selector: 'pc-form-section',
  standalone: true,
  template: `<section
    [attr.id]="sectionId() || null"
    [attr.aria-labelledby]="headingId"
    [attr.aria-describedby]="problem() ? problemId : null"
    tabindex="-1"
  >
    @switch (headingLevel()) {
      @case (3) {
        <h3 [id]="headingId" class="heading">{{ heading() }}</h3>
      }
      @case (4) {
        <h4 [id]="headingId" class="heading">{{ heading() }}</h4>
      }
      @default {
        <h2 [id]="headingId" class="heading">{{ heading() }}</h2>
      }
    }
    @if (problem()) {
      <p class="problem" [id]="problemId" role="alert">{{ problem() }}</p>
    }
    @if (intro()) {
      <p class="intro">{{ intro() }}</p>
    }
    <div class="fields"><ng-content /></div>
  </section>`,
  styles: [
    `
      :host {
        display: block;
      }

      section {
        display: grid;
        grid-template-columns: minmax(0, 1fr);
        gap: var(--pc-space-5);
        min-width: 0;
        /* Overridable, for a page with a fixed bar across its top that a section scrolled to would otherwise land under. */
        scroll-margin-top: var(--pc-form-section-scroll-margin, var(--pc-space-6));
      }

      /* The section is a scroll and focus target of last resort; the ring belongs to the field a form reveals,
         never to a section that merely scrolled. */
      section:focus {
        outline: none;
      }

      /* A section after another is set off by a hairline, the way a magazine rules between two parts of one
         piece: the form still reads as one thing under one Save, in named parts. :first-of-type counts
         pc-form-section siblings only, so a legend before the first one does not earn it a rule. */
      :host(:not(:first-of-type)) section {
        padding-top: var(--pc-space-6);
        border-top: 1px solid var(--pc-border);
      }

      .heading {
        margin: 0;
        font: 500 var(--pc-font-size-xl) / var(--pc-leading-tight) var(--pc-font-display);
        letter-spacing: var(--pc-tracking-display);
        color: var(--pc-text);
      }

      .intro {
        margin: 0;
        max-width: var(--pc-measure-prose);
        color: var(--pc-text-muted);
        font-size: var(--pc-font-size-md);
      }

      /* Tightened only when it actually follows the heading — with a problem between them it is a paragraph
         after a bordered box, and pulling it upwards would crowd them. */
      .heading + .intro {
        margin-top: calc(var(--pc-space-1) * -1);
      }

      /* The server's one sentence about a whole part, under the heading of the part it is about. Toned and
         glyphed both, so it does not depend on telling two hues apart. */
      .problem {
        display: flex;
        align-items: baseline;
        gap: var(--pc-space-2);
        margin: 0;
        max-width: var(--pc-measure-prose);
        padding: var(--pc-space-2) var(--pc-space-3);
        border: 1px solid var(--pc-danger);
        border-radius: var(--pc-radius-md);
        background: var(--pc-danger-soft);
        color: var(--pc-text);
        font-size: var(--pc-font-size-sm);
      }

      .problem::before {
        content: '!';
        flex: none;
        font-weight: 700;
        color: var(--pc-danger);
      }

      .fields {
        display: grid;
        grid-template-columns: minmax(0, 1fr);
        gap: var(--pc-space-4);
        min-width: 0;
      }

      /*
       * The reading measure, on the field wrapper rather than the control inside it: pc-field is itself a
       * single-column grid whose track floor is the control's max-content contribution, and a max-width on the
       * control *is* that contribution — so capping the control widens the field and overflows a narrow page.
       *
       * A direct child, not a descendant: a field inside a component a consumer projected here belongs to that
       * component, and reaching into it would be this section deciding how another component lays itself out.
       */
      :host ::ng-deep .fields > pc-field {
        max-width: var(--pc-form-section-measure, var(--pc-measure-field));
      }
    `,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PcFormSectionComponent {
  readonly heading = input.required<string>();

  /**
   * Which heading the section's name is. 2 by default, for a form that sits straight under the page's title. A
   * section inside a `pc-topic-card` is a level below that card's own heading, so a step of a flow passes 3: a
   * document whose headings skip a level, or repeat one, reads as a flat list to anyone moving by heading.
   */
  readonly headingLevel = input<PcFormSectionHeadingLevel>(2);

  /** One sentence under the heading. Omitted when the heading already says everything. */
  readonly intro = input('');

  /** What the server said about this whole part when it refused. Shown as an alert and described to the section. */
  readonly problem = input('');

  /** An id for the `<section>` itself, for a form that scrolls or focuses this part by id. */
  readonly sectionId = input('');

  private readonly uid = pcFormSectionUid++;
  protected readonly headingId = `pc-form-section-heading-${this.uid}`;
  protected readonly problemId = `pc-form-section-problem-${this.uid}`;
}
