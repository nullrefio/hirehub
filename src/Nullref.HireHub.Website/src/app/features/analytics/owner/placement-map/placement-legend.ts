import { ChangeDetectionStrategy, Component } from '@angular/core';
import { PLACEMENT_LEGEND, PLACEMENT_SIZE_NOTE } from './placement-map-model';

/**
 * Chunk 68d: the legend of the placement map's dot shapes, in words with the shape drawn beside each line. Shared by the Owner-tab card and the wallboard screen (`large` for a TV).
 */
@Component({
  selector: 'app-placement-legend',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <ul class="pl" data-testid="placement-legend" aria-label="Dot shapes">
      @for (item of items; track item.shape) {
        <li class="pl__item">
          <svg class="pl__shape" viewBox="-12 -12 24 24" aria-hidden="true" focusable="false">
            @switch (item.shape) {
              @case ('square') {
                <rect x="-8" y="-8" width="16" height="16" />
              }
              @case ('triangle') {
                <path d="M0,-9L9,7L-9,7Z" />
              }
              @case ('ring') {
                <circle r="8" class="pl__hollow" />
              }
              @default {
                <circle r="8" />
              }
            }
          </svg>
          <span>{{ item.text }}</span>
        </li>
      }
    </ul>
    <p class="pl__note" data-testid="placement-legend-note">{{ note }}</p>
  `,
  styles: `
    .pl {
      list-style: none;
      margin: 0.5rem 0;
      padding: 0;
      display: flex;
      flex-wrap: wrap;
      gap: 0.35rem 1.25rem;
      font-size: 0.85rem;
    }
    .pl__item {
      display: inline-flex;
      align-items: center;
      gap: 0.4rem;
    }
    .pl__shape {
      width: 1.1em;
      height: 1.1em;
      fill: currentColor;
      stroke: currentColor;
      stroke-width: 1.5;
      flex: none;
    }
    .pl__hollow {
      fill: none;
      stroke-width: 3;
    }
    .pl__note {
      margin: 0;
      font-size: 0.85rem;
    }
    :host(.pl--large) .pl,
    :host(.pl--large) .pl__note {
      font-size: clamp(1.1rem, 1.8vw, 1.6rem);
    }
  `,
})
export class PlacementLegendComponent {
  readonly items = PLACEMENT_LEGEND;
  readonly note = PLACEMENT_SIZE_NOTE;
}
