import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { of, throwError } from 'rxjs';
import { AssignmentStatusConstants } from '../../api/models/assignment-status-constants';
import { DoNotReturnScopeConstants } from '../../api/models/do-not-return-scope-constants';
import { AssignmentEvaluationSourceConstants } from '../../api/models/assignment-evaluation-source-constants';
import { CandidateService } from '../../api/services/candidate.service';
import { Permission } from '../../core/auth/auth.models';
import { AuthService } from '../../core/auth/auth.service';
import { makeAssignment } from './assignment-fixtures';
import { AssignmentService } from './assignment.service';
import { CandidateAssignmentsComponent } from './candidate-assignments';

describe('CandidateAssignmentsComponent', () => {
  const listForCandidate = vi.fn();
  const summaryGet = vi.fn();
  let canView = true;

  function create() {
    TestBed.configureTestingModule({
      imports: [CandidateAssignmentsComponent],
      providers: [
        provideRouter([]),
        { provide: AssignmentService, useValue: { listForCandidate } },
        { provide: CandidateService, useValue: { apiV1CandidatesIdEvaluationSummaryGet: summaryGet } },
        { provide: AuthService, useValue: { hasPermission: (p: Permission) => canView && p === Permission.ViewCandidates } },
      ],
    });
    const fixture = TestBed.createComponent(CandidateAssignmentsComponent);
    fixture.componentRef.setInput('candidateId', 'c1');
    fixture.detectChanges();
    return fixture;
  }

  beforeEach(() => {
    listForCandidate.mockReset();
    summaryGet.mockReset();
    summaryGet.mockReturnValue(of({ candidateId: 'c1', ratedCount: 0, averageRating: null, wouldRehireCount: 0, wouldNotRehireCount: 0, doNotReturns: [] }));
    canView = true;
  });

  const dnr = (over: object = {}) => ({
    evaluationId: 'e1', assignmentId: 'a1', ticketId: 't1', scope: DoNotReturnScopeConstants.Facility, facilityId: 'f1', facilityName: "St. Mary's", clientId: 'cl1', clientName: 'Mercy Health',
    setAt: '2026-09-12T00:00:00Z', setByName: 'Ann Admin', note: 'Did not follow unit protocol', source: AssignmentEvaluationSourceConstants.Staff, ...over,
  });

  it('shows the facility rating line and red DNR chips from the evaluation summary (Chunk 67b)', () => {
    listForCandidate.mockReturnValue(of([makeAssignment()]));
    summaryGet.mockReturnValue(of({ candidateId: 'c1', ratedCount: 6, averageRating: 4.3, wouldRehireCount: 5, wouldNotRehireCount: 1, doNotReturns: [dnr(), dnr({ evaluationId: 'e2', scope: DoNotReturnScopeConstants.Client })] }));
    const fixture = create();
    expect(summaryGet).toHaveBeenCalledWith({ id: 'c1' });
    expect(fixture.nativeElement.querySelector('[data-testid="candidate-rating-summary"]')?.textContent).toBe('Average facility rating 4.3 from 6 ratings · would rehire 5 of 6');
    const chips = Array.from(fixture.nativeElement.querySelectorAll('[data-testid="candidate-dnr-chip"]') as NodeListOf<HTMLElement>).map((c) => c.textContent?.trim());
    expect(chips).toEqual(["DNR at St. Mary's", 'DNR at Mercy Health']);
  });

  it('shows neither the line nor chips when nothing is rated, and does not ask without ViewCandidates', () => {
    listForCandidate.mockReturnValue(of([makeAssignment()]));
    const fixture = create();
    expect(fixture.nativeElement.querySelector('[data-testid="candidate-rating-summary"]')).toBeNull();
    expect(fixture.nativeElement.querySelector('[data-testid="candidate-dnr-chips"]')).toBeNull();
    TestBed.resetTestingModule();
    summaryGet.mockClear();
    canView = false;
    create();
    expect(summaryGet).not.toHaveBeenCalled();
  });

  it('still lists the assignments when the summary fails', () => {
    listForCandidate.mockReturnValue(of([makeAssignment()]));
    summaryGet.mockReturnValue(throwError(() => new Error('boom')));
    const fixture = create();
    expect(fixture.nativeElement.querySelectorAll('[data-testid="candidate-assignment"]').length).toBe(1);
    expect(fixture.nativeElement.querySelector('[data-testid="candidate-dnr-chips"]')).toBeNull();
  });

  it('says so when the candidate has no assignments', () => {
    listForCandidate.mockReturnValue(of([]));
    const fixture = create();
    expect(fixture.nativeElement.querySelector('[data-testid="candidate-assignments-empty"]')).not.toBeNull();
  });

  it('lists each assignment with its status in words', () => {
    listForCandidate.mockReturnValue(of([makeAssignment(), makeAssignment({ id: 'a2', ticketId: 't2', status: AssignmentStatusConstants.Completed })]));
    const fixture = create();
    const rows = fixture.nativeElement.querySelectorAll('[data-testid="candidate-assignment"]');
    expect(rows.length).toBe(2);
    expect(rows[0].textContent).toContain('Active');
    expect(rows[1].textContent).toContain('Completed');
  });

  it('shows rates only when the server sent them', () => {
    listForCandidate.mockReturnValue(
      of([makeAssignment({ canViewRates: true, payRate: 52, billRate: 78, marginPerHour: 26 }), makeAssignment({ id: 'a2', canViewRates: false })]),
    );
    const fixture = create();
    expect(fixture.nativeElement.querySelectorAll('[data-testid="candidate-assignment-rates"]').length).toBe(1);
  });

  it('shows the planned end beside the last day worked for an assignment ended early', () => {
    listForCandidate.mockReturnValue(of([makeAssignment({ status: AssignmentStatusConstants.EndedEarly, endDate: '2026-11-20', plannedEndDate: '2026-12-19' })]));
    const fixture = create();
    const planned = fixture.nativeElement.querySelector('[data-testid="candidate-assignment-planned-end"]');
    expect(planned?.textContent).toContain('Dec 19, 2026');
    expect(planned?.textContent).toContain('Nov 20, 2026');
  });

  it('shows an alert when loading fails', () => {
    listForCandidate.mockReturnValue(throwError(() => new Error('boom')));
    const fixture = create();
    expect(fixture.nativeElement.querySelector('[role="alert"]')).not.toBeNull();
  });
});
