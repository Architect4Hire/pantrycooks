import { ChangeDetectionStrategy, Component } from '@angular/core';

/**
 * A list read down the page, one row to a line, with a rule under each row like ruled paper: a recipe's
 * ingredients, its steps.
 *
 * An attribute on the consumer's own `<ul>` or `<ol>`, so the list stays a list and every `<li>` stays the
 * consumer's — the words, the order and an icon or a badge inside a row are the feature's. A `<ul>` is a plain
 * run of rows. An `<ol>` numbers them in the margin, in the muted ink and tabular figures so the numbers line up,
 * from a CSS counter rather than the browser's marker, because a marker sits outside the row's box and would
 * start the rule after it instead of under it.
 *
 * **A row may carry its own number.** An `<li value="7">` shows 7, not its place in this list: a recipe's method
 * numbers its steps 1 to n across every group heading, the server works the numbers out, and each group is a list of
 * its own. Give the `<ol>` the matching `start` so the list's semantics agree with what is drawn. Whether a screen
 * reader speaks the drawn number as well as the item's own is the same question it was for the counter, and has not
 * been checked with one.
 *
 * **The rule belongs to the row, so the row can wrap.** A long step is as many lines as it needs and the rule
 * is under the last of them; the rule is not a background ruled at a fixed pitch, which would cut through the
 * second line of every step that wrapped. Rows sit on `--pc-border-strong`, which holds on a sheet in both
 * themes; the rule is decoration and the rows read the same without it.
 *
 * `role="list"` for the reason `ul[pcCardGrid]` gives: `list-style: none` takes the role away in Safari.
 */
@Component({
  selector: 'ul[pcRuledList], ol[pcRuledList]',
  standalone: true,
  templateUrl: './ruled-list.component.html',
  styleUrl: './ruled-list.component.scss',
  host: { role: 'list' },
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PcRuledListComponent {}
