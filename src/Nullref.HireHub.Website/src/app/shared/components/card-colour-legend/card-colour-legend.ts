import { Component, Input } from '@angular/core';
import { LegendItem } from '../kanban-card/card-colour';

/** The legend above the board for the coloured bar on the left of each card (Chunk 52b for time in stage, generalised in 52d for every
 * colour mode). Every colour is spelled out in words (each card also repeats its own colour in the bar's tooltip and accessible label), so
 * the legend is never the only way to read the bar. */
@Component({
  selector: 'app-card-colour-legend',
  standalone: true,
  templateUrl: './card-colour-legend.html',
  styleUrl: './card-colour-legend.scss',
})
export class CardColourLegendComponent {
  /** What the colours mean, e.g. "Time in stage". */
  @Input({ required: true }) title = '';
  @Input({ required: true }) items: LegendItem[] = [];
}
