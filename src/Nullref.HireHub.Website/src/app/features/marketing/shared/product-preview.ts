import { ChangeDetectionStrategy, Component } from '@angular/core';

interface BoardCard {
  initials: string;
  name: string;
  meta: string;
  /** Avatar colour (fixed mid-tone; ink initials keep contrast in both themes). */
  color: string;
  state?: 'stalled' | 'done';
  /** Scorecard progress, 0-100. */
  progress?: number;
  /** Hidden on phones so the board stays short. */
  extra?: boolean;
}

interface BoardColumn {
  label: string;
  count: number;
  go?: boolean;
  cards: BoardCard[];
}

/**
 * Hand-built, static illustration of the hiring board for the home-page hero. Pure markup --
 * no data, no API calls -- so it renders instantly for anonymous visitors and in either theme.
 * Every name here is fictional. "Stalled" mirrors the stage SLA the product already tracks.
 */
@Component({
  selector: 'app-product-preview',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './product-preview.html',
  styleUrl: './product-preview.scss',
})
export class ProductPreviewComponent {
  readonly columns: BoardColumn[] = [
    {
      label: 'Phone screen',
      count: 4,
      cards: [
        { initials: 'JT', name: 'Jonah Tran', meta: '2d in stage', color: '#3ea8e0' },
        { initials: 'LB', name: 'Leo Brandt', meta: 'Stalled · 6d in stage', color: '#ffb547', state: 'stalled' },
        { initials: 'SK', name: 'Sofia Kim', meta: '1d in stage', color: '#e06fa8', extra: true },
      ],
    },
    {
      label: 'Interview',
      count: 2,
      cards: [{ initials: 'RN', name: 'Rosa Nguyen', meta: 'Scorecards 2/4', color: '#a89eff', progress: 50 }],
    },
    {
      label: 'Offer',
      count: 1,
      go: true,
      cards: [{ initials: 'MO', name: 'Maya Ortiz', meta: 'Offer signed', color: '#3ee0a1', state: 'done' }],
    },
  ];
}
