import { signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Subject, of, throwError } from 'rxjs';
import { EvaluationReportModel } from '../../../../api/models/evaluation-report-model';
import { AnalyticsService } from '../../../../api/services/analytics.service';
import { CsvExportService } from '../../../../shared/services/csv-export.service';
import { HelpPreferencesService } from '../../../../shared/tours/help-preferences.service';
import { evaluationReport } from '../owner-fixtures';
import { EvaluationsReportComponent } from './evaluations-report';

describe('EvaluationsReportComponent (Chunk 67b-1)', () => {
  let fixture: ComponentFixture<EvaluationsReportComponent>;
  let get: ReturnType<typeof vi.fn>;
  let download: ReturnType<typeof vi.fn>;
  const el = () => fixture.nativeElement as HTMLElement;
  const q = (id: string) => el().querySelector(`[data-testid="${id}"]`) as HTMLElement | null;
  const qa = (id: string) => Array.from(el().querySelectorAll(`[data-testid="${id}"]`)) as HTMLElement[];

  function create() {
    TestBed.configureTestingModule({
      imports: [EvaluationsReportComponent],
      providers: [
        { provide: HelpPreferencesService, useValue: { hintsEnabled: signal(true) } },
        { provide: AnalyticsService, useValue: { apiV1AnalyticsEvaluationsGet: get } },
        { provide: CsvExportService, useValue: { download } },
      ],
    });
    fixture = TestBed.createComponent(EvaluationsReportComponent);
    fixture.detectChanges();
    return fixture.componentInstance;
  }

  beforeEach(() => {
    get = vi.fn(() => of(evaluationReport()));
    download = vi.fn(() => of('file.csv'));
  });

  it('loads itself and shows the sentences, a bar per facility with its value and N, and <5 for a withheld one', () => {
    create();
    expect(get).toHaveBeenCalledTimes(1);
    expect(q('owner-evaluations-summary')?.textContent).toContain('Clinicians rated 4 facilities');
    expect(q('owner-evaluations-facility-summary')?.textContent).toContain('Cedar Grove is rated highest');
    expect(q('owner-evaluations-recruiter-summary')?.textContent).toContain('Do Not Return');
    const bars = qa('owner-evaluations-bar');
    expect(bars).toHaveLength(4);
    expect(bars[0].textContent).toContain('Cedar Grove');
    expect(bars[0].textContent).toContain('4.6 of 5');
    expect(bars[0].textContent).toContain('N=12');
    expect(bars[0].textContent).toContain('Strong');
    expect(bars[2].textContent).toContain('Low');
    expect(bars[3].textContent).toContain('<5');
    expect(bars[3].querySelector('.ev__fill')).toBeNull();
    expect(bars[0].querySelector('.ev__fill')?.getAttribute('style')).toContain('width');
    expect(q('owner-evaluations-note')?.textContent).toContain('fewer than 5');
  });

  it('keeps both data tables in the page with no toggle, and the recruiter table shows <5', () => {
    create();
    expect(q('owner-evaluations-facilities')?.querySelectorAll('tbody tr')).toHaveLength(4);
    expect(qa('owner-evaluations-recruiter-row')).toHaveLength(3);
    expect(qa('owner-evaluations-recruiter-row')[2].textContent).toContain('<5');
    expect(q('owner-evaluations-recruiters')?.querySelector('caption')).not.toBeNull();
  });

  it('has a CSV button for each block with the report key and the range on screen', () => {
    create();
    const buttons = Array.from(el().querySelectorAll('app-export-csv-button button')) as HTMLButtonElement[];
    expect(buttons).toHaveLength(2);
    buttons[0].click();
    expect(download).toHaveBeenLastCalledWith('/analytics/export', { Report: 'evaluation-facilities', From: '2025-11-01', To: '2026-10-31' }, 'evaluation-facilities');
    buttons[1].click();
    expect(download).toHaveBeenLastCalledWith('/analytics/export', { Report: 'evaluation-recruiters', From: '2025-11-01', To: '2026-10-31' }, 'evaluation-recruiters');
  });

  it('ignores a slow answer to an earlier request', () => {
    const first = new Subject<EvaluationReportModel>();
    const second = new Subject<EvaluationReportModel>();
    get = vi.fn().mockReturnValueOnce(first).mockReturnValueOnce(second);
    const c = create();
    c.load();
    second.next(evaluationReport({ summary: 'Newer answer.' }));
    first.next(evaluationReport({ summary: 'Stale answer.' }));
    fixture.detectChanges();
    expect(q('owner-evaluations-summary')?.textContent).toBe('Newer answer.');
  });

  it('says it could not load and tries again', () => {
    get.mockReturnValueOnce(throwError(() => new Error('boom')));
    create();
    expect(q('owner-evaluations-error')?.textContent).toContain('could not be loaded');
    (q('owner-evaluations-retry') as HTMLButtonElement).click();
    fixture.detectChanges();
    expect(q('owner-evaluations-error')).toBeNull();
    expect(q('owner-evaluations-summary')).not.toBeNull();
  });

  it('says so with no facility rated and no recruiter row', () => {
    get.mockReturnValue(of(evaluationReport({ facilities: [], recruiters: [], summary: 'No placement was rated.' })));
    create();
    expect(qa('owner-evaluations-bar')).toHaveLength(0);
    expect(q('owner-evaluations-facilities')?.textContent).toContain('No facility was rated');
    expect(q('owner-evaluations-recruiters')?.textContent).toContain('No placement started');
  });
});
