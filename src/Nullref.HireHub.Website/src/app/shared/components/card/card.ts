import { Component, Input } from '@angular/core';

@Component({
  selector: 'app-card',
  standalone: true,
  templateUrl: './card.html',
  styleUrl: './card.scss',
  host: {
    '[class.card--flush]': 'flush',
  },
})
export class CardComponent {
  /** No inner padding — for cards whose sole content is a table or list that should
   * manage its own edge spacing (header row flush with the card's top corners). */
  @Input() flush = false;
}
