import { Component, input } from '@angular/core';
import { GoalLine } from '../goal-line-model';

/**
 * Chunk 62c: draws one goal line inside a chart's SVG: `<svg:g appGoalLine [goal]="line" />`. A dashed line (a line style, not a colour) and, unless the chart prints the words itself, its text label.
 * The layout comes from `goal-line-model.ts`; this piece only draws it, and draws nothing for a null goal, so a chart without a target looks as it always did.
 */
// An SVG child must be a real SVG element, so the component sits on a <g> (an attribute selector) instead of a custom element, which the browser would not draw inside an <svg>.
@Component({
  // eslint-disable-next-line @angular-eslint/component-selector
  selector: 'g[appGoalLine]',
  standalone: true,
  templateUrl: './goal-line.html',
  styleUrl: './goal-line.scss',
})
export class GoalLineComponent {
  readonly goal = input<GoalLine | null>(null);
  /** A thinner, shorter dash for small charts (a sparkline, a funnel bar). */
  readonly compact = input(false);
  /** `data-testid` of the line itself. */
  readonly testId = input('goal-line');
}
