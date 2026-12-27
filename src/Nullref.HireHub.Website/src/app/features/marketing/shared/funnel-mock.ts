import { ChangeDetectionStrategy, Component } from '@angular/core';

interface FunnelRow {
  stage: string;
  percent: number;
  count: number;
}

/**
 * Static funnel report mock (illustrative numbers for a fictional company, not live data),
 * shared by the home page and '/reporting'.
 */
@Component({
  selector: 'app-funnel-mock',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { 'aria-hidden': 'true', class: 'mk-mock' },
  template: `
    <div class="mk-mock__bar"><span></span><span></span><span></span><strong>Funnel pass-through · Last 90 days</strong></div>
    <div class="funnel__body">
      @for (row of rows; track row.stage) {
        <div class="funnel__row">
          <span class="funnel__label">{{ row.stage }}</span>
          <span class="funnel__track"><span class="funnel__fill" [style.width.%]="row.percent"></span></span>
          <span class="funnel__value">{{ row.count }}</span>
        </div>
      }
      <div class="funnel__kpis">
        <div><strong>18 days</strong><small>median time to offer</small></div>
        <div><strong>Referral</strong><small>top source of hires</small></div>
        <div><strong>83%</strong><small>offer acceptance</small></div>
      </div>
    </div>
  `,
  styles: `
    :host { display: block; }
.funnel__body {
  padding: 1.75rem;
  display: flex;
  flex-direction: column;
  gap: 0.85rem;
}

.funnel__row {
  display: grid;
  grid-template-columns: 6.5rem 1fr 2.5rem;
  align-items: center;
  gap: 0.75rem;
  font-size: 0.82rem;
}

.funnel__label {
  color: var(--color-text-muted);
}

.funnel__track {
  height: 0.85rem;
  border-radius: 999px;
  background: var(--color-bg-elevated);
  overflow: hidden;
}

.funnel__fill {
  display: block;
  height: 100%;
  min-width: 4px;
  border-radius: 999px;
  background: linear-gradient(90deg, var(--color-primary), var(--color-accent));
}

.funnel__value {
  text-align: right;
  font-weight: 600;
  font-variant-numeric: tabular-nums;
}

.funnel__kpis {
  display: grid;
  grid-template-columns: repeat(3, 1fr);
  gap: 0.75rem;
  margin-top: 0.75rem;
  padding-top: 1.25rem;
  border-top: 1px solid var(--color-border);

  div {
    display: flex;
    flex-direction: column;
    gap: 0.15rem;
  }

  strong {
    font-size: 1.05rem;
  }

  small {
    font-size: 0.72rem;
    color: var(--color-text-muted);
  }
}
  `,
})
export class FunnelMockComponent {
  readonly rows: FunnelRow[] = [
    { stage: 'Applied', percent: 100, count: 209 },
    { stage: 'Phone screen', percent: 58, count: 121 },
    { stage: 'Interview', percent: 34, count: 71 },
    { stage: 'Offer', percent: 11, count: 24 },
    { stage: 'Hired', percent: 4, count: 8 },
  ];
}
