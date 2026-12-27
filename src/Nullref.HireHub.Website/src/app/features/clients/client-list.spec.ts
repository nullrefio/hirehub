import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { of, throwError } from 'rxjs';
import { ClientKindConstants } from '../../api/models/client-kind-constants';
import { ClientModel } from '../../api/models/client-model';
import { AnalyticsService } from '../../api/services/analytics.service';
import { Permission } from '../../core/auth/auth.models';
import { AuthService } from '../../core/auth/auth.service';
import { ToastService } from '../../shared/notifications/toast.service';
import { HelpPreferencesService } from '../../shared/tours/help-preferences.service';
import { ClientService } from '../../shared/services/client.service';
import { ClientListComponent } from './client-list';
import { listReport } from './client-scorecard/client-scorecard-fixtures';

const client = (id: string, name: string, extra: Partial<ClientModel> = {}): ClientModel => ({
  id,
  name,
  kind: ClientKindConstants.HealthSystem,
  isActive: true,
  facilityCount: 3,
  openJobCount: 4,
  activePlacementCount: 5,
  createdAt: '2026-10-01T00:00:00Z',
  updatedAt: '2026-10-01T00:00:00Z',
  ...extra,
});

const page = (items: ClientModel[]) => ({ items, totalItems: items.length, totalPages: 1, pageNumber: 1, pageSize: 10 });

describe('ClientListComponent', () => {
  const list = vi.fn();
  const facilities = vi.fn();
  const contacts = vi.fn();
  const scorecards = vi.fn();

  function create(canManage: boolean, canViewAnalytics = false) {
    TestBed.configureTestingModule({
      imports: [ClientListComponent],
      providers: [
        provideRouter([]),
        { provide: ClientService, useValue: { list, facilities, contacts, create: vi.fn(), update: vi.fn() } },
        { provide: AuthService, useValue: { hasPermission: (p: Permission) => (canManage && p === Permission.ManageClients) || (canViewAnalytics && p === Permission.ViewAnalytics) } },
        { provide: AnalyticsService, useValue: { apiV1AnalyticsClientScorecardsGet: scorecards } },
        { provide: ToastService, useValue: { success: vi.fn(), error: vi.fn() } },
        { provide: HelpPreferencesService, useValue: { hintsEnabled: signal(true) } },
      ],
    });
    const fixture = TestBed.createComponent(ClientListComponent);
    fixture.detectChanges();
    return fixture;
  }

  const text = (fixture: { nativeElement: unknown }) => (fixture.nativeElement as HTMLElement).textContent ?? '';

  beforeEach(() => {
    [list, facilities, contacts, scorecards].forEach((f) => f.mockReset());
    facilities.mockReturnValue(of([]));
    contacts.mockReturnValue(of([]));
  });

  it('loads the first page and shows each client with its kind and counts', () => {
    list.mockReturnValue(of(page([client('c1', 'Mercy Health'), client('c2', 'Pine MSP', { kind: ClientKindConstants.Msp, facilityCount: 2 })])));
    const fixture = create(false);
    expect(list).toHaveBeenCalledWith({ search: '', includeInactive: false, pageNumber: 1, pageSize: 10 });
    const rows = (fixture.nativeElement as HTMLElement).querySelectorAll('[data-testid="client-table"] tbody tr');
    expect(rows.length).toBe(2);
    expect(rows[0].textContent).toContain('Mercy Health');
    expect(rows[0].textContent).toContain('Health system');
    expect(rows[1].textContent).toContain('MSP');
  });

  it('hides the add and edit buttons without ManageClients', () => {
    list.mockReturnValue(of(page([client('c1', 'Mercy Health')])));
    const fixture = create(false);
    const el = fixture.nativeElement as HTMLElement;
    expect(el.querySelector('[data-testid="client-new"]')).toBeNull();
    expect(el.querySelector('[aria-label="Edit Mercy Health"]')).toBeNull();
    expect(el.querySelector('a[aria-label="Open Mercy Health"]')!.getAttribute('href')).toBe('/clients/c1');
  });

  it('shows the add and edit buttons with ManageClients', () => {
    list.mockReturnValue(of(page([client('c1', 'Mercy Health')])));
    const fixture = create(true);
    const el = fixture.nativeElement as HTMLElement;
    expect(el.querySelector('[data-testid="client-new"]')).not.toBeNull();
    expect(el.querySelector('[aria-label="Edit Mercy Health"]')).not.toBeNull();
  });

  it('marks a retired client with the word "Retired"', () => {
    list.mockReturnValue(of(page([client('c1', 'Old Co', { isActive: false })])));
    expect(text(create(false))).toContain('Retired');
  });

  it('asks for retired clients when the switch is on, and goes back to page 1', () => {
    list.mockReturnValue(of(page([])));
    const fixture = create(false);
    fixture.componentInstance.pageNumber.set(3);
    fixture.componentInstance.toggleInactive(true);
    expect(list).toHaveBeenLastCalledWith({ search: '', includeInactive: true, pageNumber: 1, pageSize: 10 });
  });

  it('says there are no clients, and that none match a search', () => {
    list.mockReturnValue(of(page([])));
    const fixture = create(true);
    expect(text(fixture)).toContain('No clients yet.');
    expect(text(fixture)).toContain('Add the first one');
    fixture.componentInstance.search.set('zzz');
    fixture.detectChanges();
    expect(text(fixture)).toContain('No clients match');
  });

  it('shows an error when the list cannot be loaded', () => {
    list.mockReturnValue(throwError(() => new Error('x')));
    const fixture = create(false);
    expect(fixture.componentInstance.loadError()).toBe(true);
    expect(text(fixture)).toContain("Couldn't load the clients");
  });

  it('links each client to its page', () => {
    list.mockReturnValue(of(page([client('c1', 'Mercy Health')])));
    const fixture = create(false);
    const link = (fixture.nativeElement as HTMLElement).querySelector('.clients-page__name') as HTMLAnchorElement;
    expect(link.getAttribute('href')).toBe('/clients/c1');
  });

  it('opens a newly created client on its facilities and reloads the list', () => {
    list.mockReturnValue(of(page([])));
    const fixture = create(true);
    const c = fixture.componentInstance;
    c.editing.set(null);
    list.mockClear();
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    c.clientSaved(client('c9', 'New Co'));
    expect(c.editing()).toBeUndefined();
    expect(navigate).toHaveBeenCalledWith(['/clients', 'c9'], { queryParams: { tab: 'facilities' } });
    expect(list).toHaveBeenCalled();
  });

  it('stays on the list after an edit', () => {
    list.mockReturnValue(of(page([client('c1', 'Mercy Health')])));
    const fixture = create(true);
    const c = fixture.componentInstance;
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    c.editing.set(c.clients()[0]);
    c.clientSaved(client('c1', 'Mercy Health Systems'));
    expect(navigate).not.toHaveBeenCalled();
  });

  describe('Scorecards view (Chunk 65a)', () => {
    const q = (fixture: { nativeElement: unknown }, selector: string) => (fixture.nativeElement as HTMLElement).querySelector(selector) as HTMLElement | null;

    it('has no toggle without ViewAnalytics and never asks for scorecards', () => {
      list.mockReturnValue(of(page([client('c1', 'Mercy Health')])));
      const fixture = create(true);
      expect(q(fixture, '[data-testid="client-views"]')).toBeNull();
      fixture.componentInstance.setView('scorecards');
      fixture.detectChanges();
      expect(q(fixture, '[data-testid="client-table"]')).not.toBeNull();
      expect(q(fixture, '[data-testid="client-scorecards"]')).toBeNull();
    });

    it('opens on the list, and switching to Scorecards loads once per range and hides search and paging', () => {
      list.mockReturnValue(of(page([client('c1', 'Mercy Health')])));
      scorecards.mockReturnValue(of(listReport()));
      const fixture = create(false, true);
      expect(scorecards).not.toHaveBeenCalled();
      expect(q(fixture, '[data-testid="client-view-list"]')!.getAttribute('aria-pressed')).toBe('true');

      q(fixture, '[data-testid="client-view-scorecards"]')!.click();
      fixture.detectChanges();
      expect(scorecards).toHaveBeenCalledTimes(1);
      const params = scorecards.mock.calls[0][0];
      expect(params.to).toBe(new Date().toISOString().slice(0, 10));
      expect(q(fixture, '[data-testid="client-scorecards-table"]')).not.toBeNull();
      expect(q(fixture, '[data-testid="client-search"]')).toBeNull();
      expect(q(fixture, 'app-paginator')).toBeNull();

      q(fixture, '[data-testid="client-view-list"]')!.click();
      fixture.detectChanges();
      expect(q(fixture, '[data-testid="client-search"]')).not.toBeNull();
      q(fixture, '[data-testid="client-view-scorecards"]')!.click();
      fixture.detectChanges();
      expect(scorecards).toHaveBeenCalledTimes(1);

      q(fixture, '[data-testid="client-scorecard-preset-30"]')!.click();
      fixture.detectChanges();
      expect(scorecards).toHaveBeenCalledTimes(2);
    });

    it('shows an error with Try again when the scorecards cannot be loaded', () => {
      list.mockReturnValue(of(page([])));
      scorecards.mockReturnValueOnce(throwError(() => new Error('x'))).mockReturnValueOnce(of(listReport()));
      const fixture = create(false, true);
      fixture.componentInstance.setView('scorecards');
      fixture.detectChanges();
      expect(q(fixture, '[data-testid="client-scorecards-error"]')).not.toBeNull();
      q(fixture, '[data-testid="client-scorecards-retry"]')!.click();
      fixture.detectChanges();
      expect(q(fixture, '[data-testid="client-scorecards-table"]')).not.toBeNull();
    });
  });
});
