import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, Router, provideRouter } from '@angular/router';
import { of, throwError } from 'rxjs';
import { Permission } from '../../core/auth/auth.models';
import { AuthService } from '../../core/auth/auth.service';
import { StageMilestoneConstants } from '../../api/models/stage-milestone-constants';
import { SummaryModel } from '../../api/models/summary-model';
import { SummaryScopeConstants } from '../../api/models/summary-scope-constants';
import { ClientContactRoleConstants } from '../../api/models/client-contact-role-constants';
import { ClientKindConstants } from '../../api/models/client-kind-constants';
import { ClientModel } from '../../api/models/client-model';
import { ToastService } from '../../shared/notifications/toast.service';
import { ClientService } from '../../shared/services/client.service';
import { JobCredentialRequirementService } from '../jobs/job-credential-requirement.service';
import { SubmittalService } from '../submittals/submittal.service';
import { scorecardReport } from './client-scorecard/client-scorecard-fixtures';
import { ClientPageComponent, readClientTab } from './client-page';

const CLIENT = {
  id: 'c1',
  name: 'Mercy Health',
  kind: ClientKindConstants.HealthSystem,
  isActive: true,
  facilityCount: 2,
  openJobCount: 0,
  activePlacementCount: 0,
} as ClientModel;

const facility = (id: string, name: string, isActive = true) => ({ id, clientId: 'c1', clientName: 'Mercy Health', clientIsActive: true, name, isActive, city: 'Austin', state: 'TX' });
const contact = (id: string, firstName: string, extra: Record<string, unknown> = {}) => ({
  id,
  clientId: 'c1',
  firstName,
  lastName: 'Lee',
  role: ClientContactRoleConstants.HiringManager,
  isPrimary: false,
  isActive: true,
  ...extra,
});

const SUMMARY: SummaryModel = {
  scope: SummaryScopeConstants.Client,
  scopeId: 'c1',
  name: 'Mercy Health',
  openJobCount: 1,
  openOpeningCount: 2,
  activeCandidateCount: 3,
  candidatesByStage: [{ milestone: StageMilestoneConstants.Screen, count: 3 }],
  activePlacementCount: 1,
  endingSoonCount: 0,
  endingSoonDays: 28,
  submittalsAwaitingCount: 0,
  submittalsNoReplyCount: 0,
  noReplyAfterHours: 48,
  requiredCredentialCount: 0,
  jobs: [{ jobId: 'j1', title: 'ICU RN', isOpen: true, facilityName: 'North', openOpeningCount: 2, activeCandidateCount: 3 }],
  jobsTruncated: false,
  placements: [{ assignmentId: 'a1', ticketId: 't1', candidateId: 'p1', candidateName: 'Pat Doe', jobId: 'j1', jobTitle: 'ICU RN', facilityName: 'North', endDate: '2026-11-01', daysLeft: 32 }],
  placementsTruncated: false,
};

describe('readClientTab', () => {
  it('falls back to the summary for a missing or unknown tab', () => {
    expect(readClientTab(null)).toBe('summary');
    expect(readClientTab('nope')).toBe('summary');
    expect(readClientTab('contacts')).toBe('contacts');
    expect(readClientTab('credentials')).toBe('credentials');
  });
});

describe('ClientPageComponent', () => {
  const get = vi.fn();
  const summary = vi.fn();
  const facilities = vi.fn();
  const contacts = vi.fn();
  const submittalList = vi.fn();
  const credentialRequirements = vi.fn();
  const credentialTypes = vi.fn();
  const scorecard = vi.fn();

  function create(canManage: boolean, tab: string | null = null, canViewAnalytics = false) {
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        { provide: ClientService, useValue: { get, summary, facilities, contacts, credentialRequirements, scorecard } },
        { provide: JobCredentialRequirementService, useValue: { types: credentialTypes } },
        { provide: SubmittalService, useValue: { list: submittalList } },
        { provide: AuthService, useValue: { hasPermission: (p: Permission) => (canManage && p === Permission.ManageClients) || (canViewAnalytics && p === Permission.ViewAnalytics), currentUser: () => null } },
        { provide: ToastService, useValue: { success: vi.fn(), error: vi.fn() } },
        { provide: ActivatedRoute, useValue: { snapshot: { paramMap: { get: () => 'c1' }, queryParamMap: { get: (k: string) => (k === 'tab' ? tab : null) } } } },
      ],
    });
    const fixture = TestBed.createComponent(ClientPageComponent);
    fixture.detectChanges();
    return fixture;
  }

  const el = (fixture: { nativeElement: unknown }) => fixture.nativeElement as HTMLElement;

  beforeEach(() => {
    [get, summary, facilities, contacts, credentialRequirements, credentialTypes, scorecard].forEach((f) => f.mockReset());
    credentialRequirements.mockReturnValue(of([]));
    credentialTypes.mockReturnValue(of([]));
    get.mockReturnValue(of(CLIENT));
    summary.mockReturnValue(of(SUMMARY));
    facilities.mockReturnValue(of([facility('f2', 'Retired Wing', false), facility('f1', 'North')]));
    contacts.mockReturnValue(of([contact('k2', 'Zed', { isActive: false }), contact('k1', 'Ann', { isPrimary: true, email: 'ann@mercy.test', facilityName: 'North' })]));
  });

  it('opens on the Summary tab with the seven tabs and the summary cards', () => {
    const fixture = create(false);
    const tabs = Array.from(el(fixture).querySelectorAll('[role="tab"]')).map((t) => t.textContent!.trim());
    expect(tabs).toEqual(['Summary', 'Facilities', 'Contacts', 'Credentials', 'Jobs', 'Placements', 'Submittals']);
    expect(el(fixture).querySelector('[role="tab"][aria-selected="true"]')!.textContent).toContain('Summary');
    expect(el(fixture).querySelector('[data-testid="summary-cards"]')).not.toBeNull();
    expect(summary).toHaveBeenCalledWith('c1');
  });

  it('shows the scorecard above the summary cards only with ViewAnalytics (Chunk 65a)', () => {
    scorecard.mockReturnValue(of(scorecardReport()));
    const without = create(false);
    expect(el(without).querySelector('app-client-scorecard')).toBeNull();
    expect(scorecard).not.toHaveBeenCalled();
    TestBed.resetTestingModule();

    const withAnalytics = create(false, null, true);
    const card = el(withAnalytics).querySelector('app-client-scorecard');
    expect(card).not.toBeNull();
    expect(scorecard).toHaveBeenCalledWith('c1', expect.any(String), expect.any(String));
    expect(card!.compareDocumentPosition(el(withAnalytics).querySelector('[data-testid="summary-cards"]')!) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
  });

  it('opens on the tab named in the address', () => {
    const fixture = create(false, 'contacts');
    expect(el(fixture).querySelector('[data-testid="contact-table"]')).not.toBeNull();
  });

  it('puts the tab in the address when one is picked, and moves with the arrow keys', () => {
    const fixture = create(false);
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    const tablist = el(fixture).querySelector('[role="tablist"]') as HTMLElement;
    tablist.dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowRight', bubbles: true }));
    fixture.detectChanges();
    expect(fixture.componentInstance.activeTab()).toBe('facilities');
    expect(navigate).toHaveBeenCalledWith([], expect.objectContaining({ queryParams: { tab: 'facilities' } }));
    tablist.dispatchEvent(new KeyboardEvent('keydown', { key: 'End', bubbles: true }));
    expect(fixture.componentInstance.activeTab()).toBe('submittals');
  });

  it('shows the client\'s Submittals tab: the list, narrowed to this client', () => {
    submittalList.mockReturnValue(of({ items: [], pageNumber: 1, pageSize: 10, totalItems: 0, totalPages: 0 }));
    const fixture = create(false, 'submittals');

    expect(el(fixture).querySelector('[data-testid="submittal-list"]')).not.toBeNull();
    expect(el(fixture).querySelector('#client-panel-submittals')!.textContent).toContain('Mercy Health');
    expect(submittalList).toHaveBeenCalledWith(expect.objectContaining({ clientId: 'c1' }));
    expect(readClientTab('submittals')).toBe('submittals');
  });

  it('shows the client\'s Credentials tab (Chunk 57c) and refreshes the summary after a save', () => {
    credentialRequirements.mockReturnValue(of([{ credentialTypeId: 't1', typeName: 'Consent', category: 'Other', isRequired: true }]));
    const fixture = create(false, 'credentials');
    expect(credentialRequirements).toHaveBeenCalledWith('c1');
    expect(el(fixture).querySelector('[data-testid="client-credentials-list"]')!.textContent).toContain('Consent');

    summary.mockClear();
    fixture.componentInstance.refreshSummary();
    expect(summary).toHaveBeenCalledWith('c1');
  });

  it('lists the active facilities first, with a jobs link narrowed to the facility', () => {
    const fixture = create(false, 'facilities');
    expect(facilities).toHaveBeenCalledWith('c1', true);
    const rows = el(fixture).querySelectorAll('[data-testid="facility-table"] tbody tr');
    expect(rows[0].textContent).toContain('North');
    expect(rows[1].textContent).toContain('Retired Wing');
    expect(rows[1].textContent).toContain('Retired');
    expect(rows[0].querySelector('a')!.getAttribute('href')).toContain('facilityId=f1');
  });

  it('lists the contacts, active first', () => {
    const fixture = create(false, 'contacts');
    expect(contacts).toHaveBeenCalledWith('c1', true);
    const rows = el(fixture).querySelectorAll('[data-testid="contact-table"] tbody tr');
    expect(rows[0].textContent).toContain('Ann Lee');
    expect(rows[0].textContent).toContain('Primary');
    expect(rows[0].textContent).toContain('Hiring manager');
    expect(rows[1].textContent).toContain('Left');
  });

  it('lists the open jobs and the active placements from the summary', () => {
    const jobs = create(false, 'jobs');
    expect(el(jobs).querySelector('[data-testid="client-jobs-table"]')!.textContent).toContain('ICU RN');
    TestBed.resetTestingModule();
    const placements = create(false, 'placements');
    expect(el(placements).querySelector('[data-testid="client-placements-table"]')!.textContent).toContain('Pat Doe');
  });

  it('says so when there are no jobs or placements', () => {
    summary.mockReturnValue(of({ ...SUMMARY, jobs: [], placements: [] }));
    const jobs = create(false, 'jobs');
    expect(el(jobs).querySelector('[data-testid="client-jobs-empty"]')).not.toBeNull();
    TestBed.resetTestingModule();
    const placements = create(false, 'placements');
    expect(el(placements).querySelector('[data-testid="client-placements-empty"]')).not.toBeNull();
  });

  it('offers no add or edit buttons without ManageClients', () => {
    const fixture = create(false, 'facilities');
    expect(el(fixture).textContent).not.toContain('Add facility');
    expect(el(fixture).querySelector('[aria-label="Edit North"]')).toBeNull();
  });

  it('offers add and edit buttons with ManageClients, but not to add for a retired client', () => {
    const fixture = create(true, 'facilities');
    expect(el(fixture).textContent).toContain('Add facility');
    expect(el(fixture).querySelector('[aria-label="Edit North"]')).not.toBeNull();

    TestBed.resetTestingModule();
    get.mockReturnValue(of({ ...CLIENT, isActive: false }));
    const retired = create(true, 'facilities');
    expect(el(retired).textContent).not.toContain('Add facility');
    expect(el(retired).querySelector('[aria-label="Edit North"]')).not.toBeNull();
  });

  it('opens the facility dialog to add, and reloads after a save', () => {
    const fixture = create(true, 'facilities');
    const c = fixture.componentInstance;
    c.editingFacility.set(null);
    fixture.detectChanges();
    expect(el(fixture).querySelector('[data-testid="facility-form"]')).not.toBeNull();
    facilities.mockClear();
    c.facilitySaved();
    expect(c.editingFacility()).toBeUndefined();
    expect(facilities).toHaveBeenCalled();
  });

  it('says so when there are no facilities or contacts yet', () => {
    facilities.mockReturnValue(of([]));
    contacts.mockReturnValue(of([]));
    const f = create(false, 'facilities');
    expect(el(f).textContent).toContain('No facilities yet');
    TestBed.resetTestingModule();
    const k = create(false, 'contacts');
    expect(el(k).textContent).toContain('No contacts yet');
  });

  it('says the client was not found on a 404, and shows an error otherwise', () => {
    get.mockReturnValue(throwError(() => ({ status: 404 })));
    expect(el(create(false)).querySelector('[data-testid="client-not-found"]')).not.toBeNull();
    TestBed.resetTestingModule();
    get.mockReturnValue(throwError(() => ({ status: 500 })));
    expect(el(create(false)).querySelector('[data-testid="client-load-error"]')).not.toBeNull();
    TestBed.resetTestingModule();
    get.mockReturnValue(of(CLIENT));
    summary.mockReturnValue(throwError(() => new Error('x')));
    expect(el(create(false)).querySelector('[data-testid="client-load-error"]')).not.toBeNull();
  });
});
