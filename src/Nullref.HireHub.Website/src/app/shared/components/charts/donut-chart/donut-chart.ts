import { Component, computed, input, signal } from '@angular/core';
import { DONUT_SIZE, DonutModel, DonutPattern } from '../donut-model';

let nextDonutId = 0;

/**
 * Chunk 57b: a small hand-rolled SVG donut of counts (no chart library; none added). Built to the same rules as the other charts: a segment is told apart by colour, a fill pattern and
 * its legend row (never colour alone); the legend prints every count (and the share only when the total is 5 or more); a one-sentence summary is shown above and read out as the SVG
 * description; a data table with the same numbers is one toggle away. The total sits in the middle. The segments are not clickable: the card that holds the chart links to the board.
 */
@Component({
  selector: 'app-donut-chart',
  standalone: true,
  templateUrl: './donut-chart.html',
  styleUrl: './donut-chart.scss',
})
export class DonutChartComponent {
  readonly model = input.required<DonutModel>();
  /** Names the chart: the SVG title and the table caption. */
  readonly chartTitle = input.required<string>();
  /** One sentence saying what the chart shows; displayed, and read out as the SVG description. */
  readonly summary = input.required<string>();
  /** What a count counts, in the plural ("candidates"). */
  readonly noun = input('items');
  /** The first column of the data table ("Stage"). */
  readonly categoryHeading = input('Group');

  readonly size = DONUT_SIZE;
  readonly centre = DONUT_SIZE / 2;
  readonly showTable = signal(false);
  readonly uid = `donut-${nextDonutId++}`;
  readonly segments = computed(() => this.model().segments);

  patternUrl(pattern: DonutPattern): string | null {
    return pattern === 'solid' ? null : `url(#${this.uid}-${pattern})`;
  }

  segmentLabel(index: number): string {
    const s = this.model().segments[index];
    const share = s.percent === null ? '' : `, ${s.percent}%`;
    return `${s.label}: ${s.value} ${this.noun()}${share}`;
  }
}
