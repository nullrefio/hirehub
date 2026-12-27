import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { StageMilestoneConstants } from '../../../api/models/stage-milestone-constants';
import { SummaryModel } from '../../../api/models/summary-model';
import { SummaryScopeConstants } from '../../../api/models/summary-scope-constants';
import { SummaryCardsComponent } from './summary-cards';

const SUMMARY: SummaryModel = {
  scope: SummaryScopeConstants.Client,
  scopeId: 'c1',
  name: 'Mercy Health',
  openJobCount: 2,
  openOpeningCount: 5,
  activeCandidateCount: 6,
  candidatesByStage: [{ milestone: StageMilestoneConstants.Screen, count: 6 }],
  activePlacementCount: 1,
  endingSoonCount: 0,
  endingSoonDays: 28,
  submittalsAwaitingCount: 1,
  submittalsNoReplyCount: 1,
  noReplyAfterHours: 48,
  requiredCredentialCount: 0,
  lastActivityAt: '2026-09-29T10:00:00Z',
  jobs: [],
  jobsTruncated: false,
  placements: [],
  placementsTruncated: false,
};

describe('SummaryCardsComponent', () => {
  function create(summary: SummaryModel) {
    TestBed.configureTestingModule({ providers: [provideRouter([])] });
    const fixture = TestBed.createComponent(SummaryCardsComponent);
    fixture.componentRef.setInput('summary', summary);
    fixture.detectChanges();
    return fixture.nativeElement as HTMLElement;
  }

  it('shows a card for every number, with the client-narrowed links', () => {
    const el = create(SUMMARY);
    expect(el.querySelectorAll('[data-testid="kpi-tile"]').length).toBe(7);
    const board = el.querySelector('[data-testid="summary-card-candidates"] a') as HTMLAnchorElement;
    expect(board.getAttribute('href')).toContain('/board?clientId=c1');
    const jobs = el.querySelector('[data-testid="summary-card-open-jobs"] a') as HTMLAnchorElement;
    expect(jobs.getAttribute('href')).toContain('open=1');
  });

  it('says how many submittals have had no reply', () => {
    const el = create(SUMMARY);
    expect(el.querySelector('[data-testid="summary-card-submittals"]')!.textContent).toContain('1 with no reply for over 2 days');
  });

  it('draws the stage donut with its sentence and a board link', () => {
    const el = create(SUMMARY);
    expect(el.textContent).toContain('Candidates by stage');
    expect(el.textContent).toContain('6 candidates are in progress across 1 stage');
    expect(el.querySelector('[data-testid="summary-board-link"]')).not.toBeNull();
  });

  it('has no board link on a job summary and says when there is no activity', () => {
    const el = create({ ...SUMMARY, scope: SummaryScopeConstants.Job, lastActivityAt: null });
    expect(el.querySelector('[data-testid="summary-board-link"]')).toBeNull();
    expect(el.querySelector('[data-testid="summary-last-activity"]')!.textContent).toContain('No activity yet');
  });
});
