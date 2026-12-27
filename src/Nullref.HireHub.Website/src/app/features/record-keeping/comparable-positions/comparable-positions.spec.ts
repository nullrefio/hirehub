import { HttpErrorResponse } from '@angular/common/http';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { NEVER, Observable, of, throwError } from 'rxjs';
import { ComparablePosition } from '../../../shared/models/record-keeping';
import { RecordKeepingService } from '../../../shared/services/record-keeping.service';
import { ComparablePositionsComponent } from './comparable-positions';

const pos = (over: Partial<ComparablePosition> = {}): ComparablePosition => ({
  candidateId: 'c1',
  candidateDisplayName: 'Alice',
  ticketId: 't1',
  stageIdAsOfDate: 's1',
  stageNameAsOfDate: 'Screen',
  currentStageId: 's1',
  currentStageName: 'Screen',
  ...over,
});

describe('ComparablePositionsComponent', () => {
  const getComparablePositions = vi.fn<(jobId: string, asOf: string) => Observable<ComparablePosition[]>>();

  let lastFixture: ComponentFixture<ComparablePositionsComponent>;

  function create() {
    TestBed.configureTestingModule({
      imports: [ComparablePositionsComponent],
      providers: [{ provide: RecordKeepingService, useValue: { getComparablePositions } }],
    });
    const fixture = TestBed.createComponent(ComparablePositionsComponent);
    fixture.detectChanges();
    lastFixture = fixture;
    return fixture.componentInstance;
  }

  beforeEach(() => getComparablePositions.mockReset());

  it('starts un-searched with an invalid form', () => {
    const c = create();
    expect(c.searched()).toBe(false);
    expect(c.results()).toEqual([]);
    expect(c.form.invalid).toBe(true);
  });

  it('does not search when the form is invalid', () => {
    const c = create();
    c.search();
    expect(getComparablePositions).not.toHaveBeenCalled();
    expect(c.form.controls.jobId.touched).toBe(true);
    expect(c.loading()).toBe(false);
  });

  it('converts the date to ISO and stores the results', () => {
    const rows = [pos(), pos({ ticketId: 't2' })];
    getComparablePositions.mockReturnValue(of(rows));
    const c = create();
    c.form.setValue({ jobId: 'job-1', asOfDate: '2026-01-15' });
    c.search();
    expect(getComparablePositions).toHaveBeenCalledWith('job-1', new Date('2026-01-15').toISOString());
    expect(c.results()).toEqual(rows);
    expect(c.searched()).toBe(true);
    expect(c.loading()).toBe(false);
    expect(c.loadError()).toBe(false);
  });

  it('treats an empty result as searched-with-nothing-found', () => {
    getComparablePositions.mockReturnValue(of([]));
    const c = create();
    c.form.setValue({ jobId: 'job-1', asOfDate: '2026-01-15' });
    c.search();
    expect(c.results()).toEqual([]);
    expect(c.searched()).toBe(true);
  });

  it('records the server message on failure and empties the results', () => {
    getComparablePositions.mockReturnValue(
      throwError(() => new HttpErrorResponse({ status: 404, error: { message: 'No such job' } })),
    );
    const c = create();
    c.form.setValue({ jobId: 'job-1', asOfDate: '2026-01-15' });
    c.search();
    expect(c.loadError()).toBe(true);
    expect(c.errorMessage()).toBe('No such job');
    expect(c.results()).toEqual([]);
    expect(c.loading()).toBe(false);
    expect(c.searched()).toBe(false);
  });

  it('a search that fails after a successful one clears stale rows and does not count as searched', () => {
    const c = create();
    c.form.setValue({ jobId: 'job-1', asOfDate: '2026-01-15' });
    getComparablePositions.mockReturnValue(of([pos()]));
    c.search();
    expect(c.searched()).toBe(true);
    getComparablePositions.mockReturnValue(throwError(() => new HttpErrorResponse({ status: 500 })));
    c.search();
    expect(c.loadError()).toBe(true);
    expect(c.results()).toEqual([]);
    expect(c.searched()).toBe(false);
  });

  it('uses a generic message when the failure has no body', () => {
    getComparablePositions.mockReturnValue(throwError(() => new HttpErrorResponse({ status: 500 })));
    const c = create();
    c.form.setValue({ jobId: 'job-1', asOfDate: '2026-01-15' });
    c.search();
    expect(c.errorMessage()).toBe("Couldn't load comparable positions for that job.");
  });

  it('stageChanged compares the as-of stage with the current stage', () => {
    const c = create();
    expect(c.stageChanged(pos())).toBe(false);
    expect(c.stageChanged(pos({ currentStageId: 's2' }))).toBe(true);
  });

  it('shows a skeleton table while a search is in flight', () => {
    getComparablePositions.mockReturnValue(NEVER);
    const c = create();
    c.form.setValue({ jobId: 'job-1', asOfDate: '2026-01-15' });
    c.search();
    lastFixture.detectChanges();
    const el = lastFixture.nativeElement as HTMLElement;
    expect(el.querySelector('app-skeleton-table[aria-busy="true"]')).not.toBeNull();
    expect(el.textContent).not.toContain('No candidates found');
  });
});
