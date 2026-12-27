import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { signal } from '@angular/core';
import { of, throwError } from 'rxjs';
import { Permission } from '../../../core/auth/auth.models';
import { AuthService } from '../../../core/auth/auth.service';
import { HelpPreferencesService } from '../../../shared/tours/help-preferences.service';
import { provideUsAtlasStub } from '../../../shared/components/us-map/us-map.testing';
import { reachFixture } from '../licence-reach/licence-reach-fixtures';
import { SummaryModel } from '../../../api/models/summary-model';
import { SummaryScopeConstants } from '../../../api/models/summary-scope-constants';
import { JobService } from '../../../shared/services/job.service';
import { JobSummaryDialogComponent } from './job-summary-dialog';

const SUMMARY = {
  scope: SummaryScopeConstants.Job,
  scopeId: 'j1',
  name: 'ICU RN',
  openJobCount: 1,
  openOpeningCount: 2,
  activeCandidateCount: 0,
  candidatesByStage: [],
  activePlacementCount: 0,
  endingSoonCount: 0,
  endingSoonDays: 28,
  submittalsAwaitingCount: 0,
  submittalsNoReplyCount: 0,
  noReplyAfterHours: 48,
  requiredCredentialCount: 0,
  jobs: [],
  jobsTruncated: false,
  placements: [],
  placementsTruncated: false,
} as SummaryModel;

describe('JobSummaryDialogComponent', () => {
  const summary = vi.fn();
  const licenceReach = vi.fn();
  const nearbyCandidates = vi.fn();
  let perms: Permission[] = [Permission.ViewCandidates];

  function create() {
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        provideUsAtlasStub(),
        { provide: JobService, useValue: { summary, licenceReach, nearbyCandidates } },
        { provide: AuthService, useValue: { hasPermission: (p: Permission) => perms.includes(p) } },
        { provide: HelpPreferencesService, useValue: { hintsEnabled: signal(true) } },
      ],
    });
    const fixture = TestBed.createComponent(JobSummaryDialogComponent);
    fixture.componentInstance.jobId = 'j1';
    fixture.componentInstance.title = 'ICU RN';
    fixture.detectChanges();
    return fixture.nativeElement as HTMLElement;
  }

  beforeEach(() => {
    summary.mockReset();
    licenceReach.mockReset();
    licenceReach.mockReturnValue(of(reachFixture()));
    nearbyCandidates.mockReset().mockReturnValue(of({ facilityName: 'Riverside', facilityLatitude: 45.5, facilityLongitude: -122.6, originStatus: 'Known', withinMiles: 50, totalWithin: 0, noLocationCount: 0, items: [] }));
    perms = [Permission.ViewCandidates];
  });

  it('loads the job summary and shows its cards', () => {
    summary.mockReturnValue(of(SUMMARY));
    const el = create();
    expect(summary).toHaveBeenCalledWith('j1');
    expect(el.querySelector('[data-testid="summary-cards"]')).not.toBeNull();
    expect(el.textContent).toContain('ICU RN');
  });

  it('says it cannot show the summary when the server refuses', () => {
    summary.mockReturnValue(throwError(() => ({ status: 403 })));
    expect(create().querySelector('[data-testid="job-summary-error"]')).not.toBeNull();
  });

  it('shows the licence-reach bar under the cards for a viewer with ViewCandidates', () => {
    summary.mockReturnValue(of(SUMMARY));
    const el = create();
    expect(licenceReach).toHaveBeenCalledWith('j1');
    expect(el.querySelector('[data-testid="licence-reach"]')).not.toBeNull();
  });

  it('hides licence reach, and does not ask for it, without ViewCandidates', () => {
    perms = [];
    summary.mockReturnValue(of(SUMMARY));
    const el = create();
    expect(licenceReach).not.toHaveBeenCalled();
    expect(nearbyCandidates).not.toHaveBeenCalled();
    expect(el.querySelector('[data-testid="nearby-candidates"]')).toBeNull();
    expect(el.querySelector('[data-testid="licence-reach"]')).toBeNull();
    expect(el.querySelector('[data-testid="summary-cards"]')).not.toBeNull();
  });

  it('shows Nearby candidates under the licence reach for a viewer with ViewCandidates (Chunk 68c)', () => {
    summary.mockReturnValue(of(SUMMARY));
    const el = create();
    expect(nearbyCandidates).toHaveBeenCalledWith('j1', 50);
    expect(el.querySelector('[data-testid="nearby-candidates"]')).not.toBeNull();
  });

  it('keeps the summary when the nearby section fails to load (Chunk 68c)', () => {
    summary.mockReturnValue(of(SUMMARY));
    nearbyCandidates.mockReturnValue(throwError(() => ({ status: 500 })));
    const el = create();
    expect(el.querySelector('[data-testid="nearby-candidates"]')).toBeNull();
    expect(el.querySelector('[data-testid="summary-cards"]')).not.toBeNull();
  });
});
