import { Component, computed, input, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { ClientScorecardListModel } from '../../../api/models/client-scorecard-list-model';
import { ClientScorecardModel } from '../../../api/models/client-scorecard-model';
import { ExportCsvButtonComponent } from '../../../shared/components/export-csv-button/export-csv-button';
import { ExportParams } from '../../../shared/utils/csv-export';
import { reportDays } from '../client-scorecard/client-scorecard-model';
import {
  ScorecardCell,
  ScorecardColumn,
  ScorecardSortColumn,
  SortDirection,
  ariaSort,
  buildColumns,
  cellOf,
  describeScorecards,
  nextSort,
  sortRows,
} from './client-scorecards-model';

/**
 * Chunk 65a: the "Scorecards" view of the client list: one row per client with its counts and figures, the agency row at the foot, sortable by any column. Headers are buttons (Enter and Space sort) and carry `aria-sort`;
 * a withheld figure prints "<5". The parent loads the list; the table only sorts it in the browser.
 */
@Component({
  selector: 'app-client-scorecards-table',
  standalone: true,
  imports: [RouterLink, ExportCsvButtonComponent],
  templateUrl: './client-scorecards-table.html',
  styleUrl: './client-scorecards-table.scss',
})
export class ClientScorecardsTableComponent {
  readonly report = input.required<ClientScorecardListModel>();

  readonly sort = signal<{ column: ScorecardSortColumn; direction: SortDirection } | null>(null);

  readonly columns = computed<ScorecardColumn[]>(() => buildColumns(this.report()));
  readonly rows = computed<ClientScorecardModel[]>(() => {
    const s = this.sort();
    return sortRows(this.report().clients, s?.column ?? null, s?.direction ?? 'asc');
  });
  readonly summary = computed(() => describeScorecards(this.report(), this.sort(), this.columns()));
  readonly days = computed(() => reportDays(this.report()));
  readonly ariaSort = (column: ScorecardSortColumn) => ariaSort(this.sort(), column);

  exportParams(): ExportParams {
    const r = this.report();
    return { Report: 'client-scorecards', From: r.from, To: r.to };
  }

  sortBy(column: ScorecardSortColumn): void {
    this.sort.set(nextSort(this.sort(), column));
  }

  cell(row: ClientScorecardModel, column: ScorecardColumn): ScorecardCell {
    return cellOf(row, column, this.report().minimumSampleSize);
  }

  /** The words of a sort button for a screen reader: the column and what a press does. */
  sortLabel(column: ScorecardColumn): string {
    const current = this.ariaSort(column.key);
    return current === 'none' ? `Sort by ${column.label}` : `${column.label}, sorted ${current}. Press to reverse.`;
  }
}
