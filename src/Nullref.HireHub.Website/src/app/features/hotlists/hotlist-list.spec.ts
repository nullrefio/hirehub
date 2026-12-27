import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { of, throwError } from 'rxjs';
import { HotlistModel } from '../../api/models/hotlist-model';
import { SavedViewShareScopeConstants } from '../../api/models/saved-view-share-scope-constants';
import { ToastService } from '../../shared/notifications/toast.service';
import { ConfirmService } from '../../shared/services/confirm.service';
import { HotlistListComponent } from './hotlist-list';
import { HotlistService } from './hotlist.service';

const list = (extra: Partial<HotlistModel> = {}): HotlistModel => ({
  id: 'h1', name: 'Hot ICU RNs - available Nov', description: 'Call first', ownerUserId: 'u1', ownerName: 'Dana Admin', shareScope: SavedViewShareScopeConstants.Tenant, isOwner: true,
  candidateCount: 15, jobCount: 1, clientContactCount: 1, itemCount: 17, modifiedTimestamp: '2026-10-09T10:00:00Z', ...extra,
});

describe('HotlistListComponent', () => {
  const service = { list: vi.fn(), delete: vi.fn() };
  const confirm = { confirmDelete: vi.fn() };
  const toast = { success: vi.fn(), error: vi.fn() };

  function create() {
    TestBed.configureTestingModule({
      providers: [provideRouter([]), { provide: HotlistService, useValue: service }, { provide: ConfirmService, useValue: confirm }, { provide: ToastService, useValue: toast }],
    });
    const fixture = TestBed.createComponent(HotlistListComponent);
    fixture.detectChanges();
    return { fixture, component: fixture.componentInstance, el: fixture.nativeElement as HTMLElement };
  }

  beforeEach(() => {
    Object.values(service).forEach((f) => f.mockReset());
    confirm.confirmDelete.mockReset();
    toast.success.mockReset();
    toast.error.mockReset();
  });

  it('shows each list with its counts, who can see it in words and its owner', () => {
    service.list.mockReturnValue(of([list(), list({ id: 'h2', name: 'Theirs', isOwner: false, ownerName: 'Sam Recruiter', shareScope: SavedViewShareScopeConstants.Tenant, description: null })]));
    const { el } = create();

    const rows = el.querySelectorAll('[data-testid="hotlist-row"]');
    expect(rows.length).toBe(2);
    expect(rows[0].textContent).toContain('17 entries: 15 candidates, 1 job, 1 contact');
    expect(rows[0].querySelector('[data-testid="hotlist-scope"]')?.textContent).toContain('Shared with the company');
    expect(rows[0].querySelector('[data-testid="hotlist-open"]')?.getAttribute('href')).toBe('/hotlists/h1');
    expect(rows[1].textContent).toContain('Sam Recruiter');
  });

  it('offers Edit and Delete on your own lists only', () => {
    service.list.mockReturnValue(of([list(), list({ id: 'h2', isOwner: false })]));
    const { el } = create();

    const rows = el.querySelectorAll('[data-testid="hotlist-row"]');
    expect(rows[0].querySelector('[data-testid="hotlist-edit"]')).not.toBeNull();
    expect(rows[0].querySelector('[data-testid="hotlist-delete"]')).not.toBeNull();
    expect(rows[1].querySelector('[data-testid="hotlist-edit"]')).toBeNull();
    expect(rows[1].querySelector('[data-testid="hotlist-delete"]')).toBeNull();
  });

  it('says how to start when there are none', () => {
    service.list.mockReturnValue(of([]));
    const { el } = create();
    expect(el.querySelector('[data-testid="hotlist-empty"]')?.textContent).toContain('No hotlists yet');
  });

  it('shows an alert with a retry when the lists cannot be loaded', () => {
    service.list.mockReturnValueOnce(throwError(() => new Error('offline'))).mockReturnValue(of([list()]));
    const { component, fixture, el } = create();
    expect(el.querySelector('[data-testid="hotlist-error"]')).not.toBeNull();

    component.load();
    fixture.detectChanges();

    expect(el.querySelector('[data-testid="hotlist-error"]')).toBeNull();
    expect(el.querySelectorAll('[data-testid="hotlist-row"]').length).toBe(1);
  });

  it('opens the dialog to create, and reloads after it saves', () => {
    service.list.mockReturnValue(of([]));
    const { component, fixture, el } = create();

    (el.querySelector('[data-testid="hotlist-new"]') as HTMLElement | null)?.click();
    component.editing.set(null);
    fixture.detectChanges();
    expect(el.querySelector('[data-testid="hotlist-form"]')).not.toBeNull();

    component.saved();
    fixture.detectChanges();
    expect(component.editing()).toBeUndefined();
    expect(service.list).toHaveBeenCalledTimes(2);
  });

  it('deletes only after the person confirms', async () => {
    service.list.mockReturnValue(of([list()]));
    service.delete.mockReturnValue(of(undefined));
    confirm.confirmDelete.mockResolvedValueOnce(false).mockResolvedValueOnce(true);
    const { component } = create();

    await component.remove(list());
    expect(service.delete).not.toHaveBeenCalled();

    await component.remove(list());
    expect(service.delete).toHaveBeenCalledWith('h1');
    expect(toast.success).toHaveBeenCalledWith('Hotlist deleted.');
  });
});
