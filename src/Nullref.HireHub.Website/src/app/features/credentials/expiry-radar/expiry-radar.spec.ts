import { HttpErrorResponse } from '@angular/common/http';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { of, throwError } from 'rxjs';
import { CandidateCredentialStatusConstants } from '../../../api/models/candidate-credential-status-constants';
import { CredentialCategoryConstants } from '../../../api/models/credential-category-constants';
import { CredentialExpiryCountsModel } from '../../../api/models/credential-expiry-counts-model';
import { CredentialExpiryRadarModel } from '../../../api/models/credential-expiry-radar-model';
import { CredentialRadarGroupConstants } from '../../../api/models/credential-radar-group-constants';
import { ExpiringCredentialModel } from '../../../api/models/expiring-credential-model';
import { Permission } from '../../../core/auth/auth.models';
import { AuthService } from '../../../core/auth/auth.service';
import { CredentialRadarService } from './credential-radar.service';
import { ExpiryRadarComponent } from './expiry-radar';

const counts = (licence = 0, lifeSupport = 0, health = 0, other = 0): CredentialExpiryCountsModel => ({
  licence,
  lifeSupport,
  health,
  other,
  total: licence + lifeSupport + health + other,
});

const iso = (offset: number) => new Date(Date.UTC(2026, 9, 5 + offset)).toISOString().slice(0, 10);

const row = (over: Partial<ExpiringCredentialModel>): ExpiringCredentialModel => ({
  credentialId: 'c1',
  candidateId: 'p1',
  name: 'Ada Lovelace',
  credentialType: 'BLS',
  category: CredentialCategoryConstants.Certification,
  group: CredentialRadarGroupConstants.LifeSupport,
  expiresOn: iso(3),
  daysUntilExpiry: 3,
  isExpired: false,
  status: CandidateCredentialStatusConstants.Verified,
  onAssignment: false,
  ...over,
});

const ROWS: ExpiringCredentialModel[] = [
  row({ credentialId: 'expired', name: 'Eve Old', credentialType: 'TB test', group: CredentialRadarGroupConstants.Health, expiresOn: iso(-10), daysUntilExpiry: -10, isExpired: true }),
  row({ credentialId: 'bls', name: 'Ada Lovelace', credentialType: 'BLS', expiresOn: iso(3), daysUntilExpiry: 3, activeTicketJob: 'Travel RN', activeTicketId: 't1' }),
  row({ credentialId: 'lic', name: 'Bea Cole', credentialType: 'State licence', group: CredentialRadarGroupConstants.Licence, expiresOn: iso(9), daysUntilExpiry: 9, status: CandidateCredentialStatusConstants.Submitted }),
  row({ credentialId: 'acls', name: 'Cy Dunn', credentialType: 'ACLS', expiresOn: iso(10), daysUntilExpiry: 10, lastReminderAt: new Date(Date.now() - 2 * 3_600_000).toISOString() }),
];

const radar = (): CredentialExpiryRadarModel => ({
  today: iso(0),
  days: 90,
  lookbackDays: 90,
  truncated: false,
  onAssignmentAvailable: false,
  gpAtRiskAvailable: false,
  alreadyExpired: counts(0, 0, 1, 0),
  items: ROWS,
  weeks: Array.from({ length: 13 }, (_, i) => ({
    index: i,
    startsOn: iso(i * 7),
    endsOn: iso(i * 7 + 6),
    isCurrentWeek: i === 0,
    counts: i === 0 ? counts(0, 1, 0, 0) : i === 1 ? counts(1, 1, 0, 0) : counts(),
  })),
});

describe('ExpiryRadarComponent', () => {
  let fixture: ComponentFixture<ExpiryRadarComponent>;
  let getExpiring: ReturnType<typeof vi.fn>;
  let sendReminder: ReturnType<typeof vi.fn>;

  function create(opts: { canEdit?: boolean; result?: unknown } = {}) {
    getExpiring = vi.fn(() => opts.result ?? of(radar()));
    sendReminder = vi.fn();
    TestBed.configureTestingModule({
      imports: [ExpiryRadarComponent],
      providers: [
        provideRouter([]),
        { provide: CredentialRadarService, useValue: { getExpiring, sendRenewalReminder: sendReminder } },
        {
          provide: AuthService,
          useValue: {
            hasPermission: (p: Permission) => (opts.canEdit ?? true) && p === Permission.EditCandidates,
            currentUser: () => ({ userId: 'me' }),
          },
        },
      ],
    });
    fixture = TestBed.createComponent(ExpiryRadarComponent);
    fixture.detectChanges();
    return fixture.componentInstance;
  }

  const el = () => fixture.nativeElement as HTMLElement;
  const rowIds = () => Array.from(el().querySelectorAll('[data-testid="radar-row"]')).map((r) => r.querySelector('.radar__name')?.textContent?.trim());
  const bar = (key: string) => el().querySelector(`[data-testid="sbc-bar-${key}"]`) as SVGGElement;

  it('loads the next 90 days for everyone and shows the chart summary and every row', () => {
    create();

    expect(getExpiring).toHaveBeenCalledWith(90, null);
    expect(el().querySelector('[data-testid="sbc-summary"]')?.textContent).toContain('3 credentials expire in the next 13 weeks');
    expect(rowIds()).toEqual(['Eve Old', 'Ada Lovelace', 'Bea Cole', 'Cy Dunn']);
  });

  it('shows the GP at risk line, column and summary only when the server sent the money (Chunk 64b)', () => {
    const rows = [row({ credentialId: 'bls', name: 'Ada Lovelace', gpAtRisk: 4200.4 }), row({ credentialId: 'tb', name: 'Eve Old', gpAtRisk: null })];
    create({ result: of({ ...radar(), items: rows, gpAtRiskAvailable: true, totalGpAtRisk: 4200.4 }) });

    expect(el().querySelector('[data-testid="radar-gp-line"]')?.textContent).toContain('$4,200 GP at risk on live assignments');
    expect(el().querySelector('[data-testid="sbc-summary"]')?.textContent).toContain('$4,200 GP at risk on live assignments');
    expect(Array.from(el().querySelectorAll('th')).map((h) => h.textContent?.trim())).toContain('GP at risk');
    expect(Array.from(el().querySelectorAll('[data-testid="radar-gp-cell"]')).map((c) => c.textContent?.trim())).toEqual(['$4,200', 'None']);
  });

  it('has no GP at risk line or column without rates (Chunk 64b)', () => {
    create();

    expect(el().querySelector('[data-testid="radar-gp-line"]')).toBeNull();
    expect(el().querySelector('[data-testid="radar-gp-cell"]')).toBeNull();
    expect(Array.from(el().querySelectorAll('th')).map((h) => h.textContent?.trim())).not.toContain('GP at risk');
  });

  it('draws the already-expired bar and one per week, with this week marked', () => {
    create();

    expect(el().querySelectorAll('[data-testid^="sbc-bar-"]').length).toBe(14);
    expect(bar('w0').textContent).toContain('this week');
    expect(bar('expired').textContent).toContain('Expired');
  });

  it('filters the table to a clicked bar and back again', () => {
    const c = create();

    bar('w1').dispatchEvent(new Event('click'));
    fixture.detectChanges();

    expect(c.selectedKey()).toBe('w1');
    expect(rowIds()).toEqual(['Bea Cole', 'Cy Dunn']);
    expect(el().querySelector('[data-testid="radar-chip"]')?.textContent).toContain('Week of 12 Oct to 18 Oct (2)');

    bar('w1').dispatchEvent(new Event('click'));
    fixture.detectChanges();
    expect(rowIds()).toHaveLength(4);
    expect(el().querySelector('[data-testid="radar-chip"]')).toBeNull();
  });

  it('shows only the expired rows for the already-expired bar, and clears with the link', () => {
    create();

    bar('expired').dispatchEvent(new Event('click'));
    fixture.detectChanges();
    expect(rowIds()).toEqual(['Eve Old']);

    (el().querySelector('[data-testid="radar-clear"]') as HTMLButtonElement).click();
    fixture.detectChanges();
    expect(rowIds()).toHaveLength(4);
  });

  it('says a selected bar is empty when it has no rows', () => {
    create();

    bar('w5').dispatchEvent(new Event('click'));
    fixture.detectChanges();

    expect(el().querySelector('[data-testid="radar-empty"]')?.textContent).toContain('No credentials in this bar');
  });

  it('sorts by a clicked column, reverses on a second click and reports aria-sort', () => {
    create();
    const header = (key: string) => el().querySelector(`[data-testid="sort-${key}"]`) as HTMLButtonElement;
    const th = (key: string) => header(key).closest('th') as HTMLElement;

    header('name').click();
    fixture.detectChanges();
    expect(rowIds()).toEqual(['Ada Lovelace', 'Bea Cole', 'Cy Dunn', 'Eve Old']);
    expect(th('name').getAttribute('aria-sort')).toBe('ascending');
    expect(th('expiresOn').getAttribute('aria-sort')).toBe('none');

    header('name').click();
    fixture.detectChanges();
    expect(rowIds()).toEqual(['Eve Old', 'Cy Dunn', 'Bea Cole', 'Ada Lovelace']);
    expect(th('name').getAttribute('aria-sort')).toBe('descending');
  });

  it('says why each date matters in words, not only colour', () => {
    create();

    const text = el().querySelector('[data-testid="radar-table"] tbody')?.textContent ?? '';
    expect(text).toContain('Expired 10 days ago');
    expect(text).toContain('Expires in 3 days');
    expect(text).toContain('Awaiting review');
    expect(text).toContain('Travel RN');
  });

  it('hides the on-assignment column until the server can compute it', () => {
    create();

    expect(el().querySelector('[data-testid="radar-table"]')?.textContent).not.toContain('On assignment');
  });

  describe('the reminder button', () => {
    it('sends the reminder, shows when and thanks the recruiter, and then waits out the cool-down', () => {
      const sentAt = new Date().toISOString();
      create();
      sendReminder.mockReturnValue(of({ credentialId: 'bls', lastReminderAt: sentAt, emailSent: true }));
      const button = () => el().querySelector('[data-testid="remind-bls"] button') as HTMLButtonElement;

      expect(button().disabled).toBe(false);
      button().click();
      fixture.detectChanges();

      expect(sendReminder).toHaveBeenCalledWith('bls');
      expect(el().querySelector('[data-testid="radar-notice"]')?.textContent).toContain('Reminder sent to Ada Lovelace about their BLS (by email as well).');
      expect(button().disabled).toBe(true);
      const ada = Array.from(el().querySelectorAll('[data-testid="radar-row"]')).find((r) => r.textContent?.includes('Ada Lovelace'));
      expect(ada?.textContent).toContain('Less than an hour ago');
    });

    it('is off for a candidate reminded in the last day', () => {
      create();

      expect((el().querySelector('[data-testid="remind-acls"] button') as HTMLButtonElement).disabled).toBe(true);
      expect((el().querySelector('[data-testid="remind-acls"]') as HTMLElement).getAttribute('title')).toContain('Already reminded');
    });

    it('shows the server reason and keeps the row as it was when the reminder is refused', () => {
      create();
      sendReminder.mockReturnValue(throwError(() => new HttpErrorResponse({ status: 422, error: { errors: { x: [{ code: 'already_renewed' }] } } })));

      (el().querySelector('[data-testid="remind-bls"] button') as HTMLButtonElement).click();
      fixture.detectChanges();

      expect(el().querySelector('[data-testid="radar-notice"]')?.textContent).toContain('Not sent: A newer document of this type has been uploaded');
      expect((el().querySelector('[data-testid="remind-bls"] button') as HTMLButtonElement).disabled).toBe(false);
    });

    it('is not offered to someone who cannot edit candidates', () => {
      create({ canEdit: false });

      expect(el().querySelector('[data-testid^="remind-"]')).toBeNull();
      expect(rowIds()).toHaveLength(4);
    });
  });

  it('reloads for a different look-ahead and for only my candidates', () => {
    const c = create();

    c.onDaysChange(30);
    expect(getExpiring).toHaveBeenLastCalledWith(30, null);

    c.onMineChange(true);
    expect(getExpiring).toHaveBeenLastCalledWith(30, 'me');

    c.onMineChange(false);
    expect(getExpiring).toHaveBeenLastCalledWith(30, null);
  });

  it('drops a selected bar that the new look-ahead no longer has', () => {
    const c = create();
    c.onBarSelect('w12');
    const shorter = radar();
    shorter.weeks = shorter.weeks.slice(0, 5);
    getExpiring.mockReturnValue(of(shorter));

    c.onDaysChange(30);

    expect(c.selectedKey()).toBeNull();
  });

  it('shows an error with a retry when the radar cannot be loaded', () => {
    const c = create({ result: throwError(() => new HttpErrorResponse({ status: 500 })) });

    expect(el().querySelector('[data-testid="radar-error"]')?.textContent).toContain('could not be loaded');
    getExpiring.mockReturnValue(of(radar()));
    c.load();
    fixture.detectChanges();
    expect(el().querySelector('[data-testid="radar-error"]')).toBeNull();
    expect(rowIds()).toHaveLength(4);
  });

  it('explains an empty radar instead of drawing an empty chart', () => {
    const empty = radar();
    empty.items = [];
    empty.alreadyExpired = counts();
    empty.weeks = empty.weeks.map((w) => ({ ...w, counts: counts() }));
    create({ result: of(empty) });

    expect(el().querySelector('[data-testid="sbc-empty"]')).not.toBeNull();
    expect(el().querySelector('[data-testid="radar-empty"]')?.textContent).toContain('No credentials are expiring');
  });
});
