import { DatePipe } from '@angular/common';
import { Component, computed, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { SummaryModel } from '../../../api/models/summary-model';
import { SummaryScopeConstants } from '../../../api/models/summary-scope-constants';
import { DonutChartComponent } from '../charts/donut-chart/donut-chart';
import { buildDonut } from '../charts/donut-model';
import { KpiTileComponent } from '../charts/kpi-tile/kpi-tile';
import { buildSummaryCards, stageDonutInputs, stageSentence } from './summary-model';

/**
 * Chunk 57b: the Summary tab of a client page and of a job. A row of number cards (each one a link where the destination can be narrowed to this client), the "Candidates by stage"
 * donut with its data table, and the last activity. It only draws what the server's summary already limited to what the viewer may see.
 */
@Component({
  selector: 'app-summary-cards',
  standalone: true,
  imports: [DatePipe, RouterLink, KpiTileComponent, DonutChartComponent],
  templateUrl: './summary-cards.html',
  styleUrl: './summary-cards.scss',
})
export class SummaryCardsComponent {
  readonly summary = input.required<SummaryModel>();

  readonly cards = computed(() => buildSummaryCards(this.summary()));
  readonly donut = computed(() => buildDonut(stageDonutInputs(this.summary())));
  readonly sentence = computed(() => stageSentence(this.summary()));
  readonly isClient = computed(() => this.summary().scope === SummaryScopeConstants.Client);
  readonly boardParams = computed(() => {
    const s = this.summary();
    return this.isClient() ? { clientId: s.scopeId, clientName: s.name } : null;
  });
}
