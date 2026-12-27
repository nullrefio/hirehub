import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, Router, convertToParamMap, provideRouter } from '@angular/router';
import { of, throwError } from 'rxjs';
import { HotlistItemKindConstants } from '../../api/models/hotlist-item-kind-constants';
import { HotlistItemModel } from '../../api/models/hotlist-item-model';
import { HotlistModel } from '../../api/models/hotlist-model';
import { HotlistMoveDirectionConstants } from '../../api/models/hotlist-move-direction-constants';
import { SavedViewShareScopeConstants } from '../../api/models/saved-view-share-scope-constants';
import { Permission } from '../../core/auth/auth.models';
import { AuthService } from '../../core/auth/auth.service';
import { ToastService } from '../../shared/notifications/toast.service';
import { ConfirmService } from '../../shared/services/confirm.service';
import { EmailTemplateService } from '../../shared/services/email-template.service';
import { HotlistDetailComponent } from './hotlist-detail';
import { HotlistService } from './hotlist.service';

const hotlist = (extra: Partial<HotlistModel> = {}): HotlistModel => ({
  id: 'h1', name: 'Hot ICU RNs - available Nov', ownerUserId: 'u1', ownerName: 'Dana Admin', shareScope: SavedViewShareScopeConstants.Tenant, isOwner: true,
  candidateCount: 2, jobCount: 1, clientContactCount: 0, itemCount: 3, modifiedTimestamp: '2026-10-09T10:00:00Z', ...extra,
});

const item = (extra: Partial<HotlistItemModel> = {}): HotlistItemModel => ({
  id: 'i1', kind: HotlistItemKindConstants.Candidate, ordinal: 0, candidateId: 'c1', name: 'Ada Nurse', detail: 'ICU RN', email: 'ada@x.test', addedByUserId: 'u1', addedByName: 'Dana Admin', addedAt: '2026-10-09T10:00:00Z', ...extra,
});

const page = (items: HotlistItemModel[]) => ({ items, pageNumber: 1, pageSize: 10, totalItems: items.length, totalPages: 1 });

describe('HotlistDetailComponent', () => {
  const service = { get: vi.fn(), items: vi.fn(), moveItems: vi.fn(), removeItems: vi.fn(), email: vi.fn(), delete: vi.fn() };
  const templates = { list: vi.fn() };
  const confirm = { confirm: vi.fn(), confirmDelete: vi.fn() };
  const toast = { success: vi.fn(), error: vi.fn() };

  function create(options: { permissions?: Permission[]; list?: HotlistModel } = {}) {
    const permissions = options.permissions ?? [Permission.ViewCandidates, Permission.EditCandidates];
    service.get.mockReturnValue(of(options.list ?? hotlist()));
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        { provide: ActivatedRoute, useValue: { snapshot: { paramMap: convertToParamMap({ id: 'h1' }) } } },
        { provide: HotlistService, useValue: service },
        { provide: EmailTemplateService, useValue: templates },
        { provide: AuthService, useValue: { hasPermission: (p: Permission) => permissions.includes(p) } },
        { provide: ConfirmService, useValue: confirm },
        { provide: ToastService, useValue: toast },
      ],
    });
    const fixture = TestBed.createComponent(HotlistDetailComponent);
    fixture.detectChanges();
    return { fixture, component: fixture.componentInstance, el: fixture.nativeElement as HTMLElement };
  }

  beforeEach(() => {
    Object.values(service).forEach((f) => f.mockReset());
    templates.list.mockReset();
    templates.list.mockReturnValue(of([{ id: 'e1', name: 'Hello', subject: 's', body: 'b' }]));
    confirm.confirm.mockReset();
    confirm.confirmDelete.mockReset();
    toast.success.mockReset();
    toast.error.mockReset();
    service.items.mockReturnValue(of(page([item(), item({ id: 'i2', ordinal: 1, kind: HotlistItemKindConstants.Job, candidateId: null, jobId: 'j1', name: 'ICU RN, nights' })])));
  });

  it('shows the list, its counts and who can see it, and the entries as a grid with a word for each type', () => {
    const { el } = create();

    expect(el.querySelector('[data-testid="hotlist-title"]')?.textContent).toContain('Hot ICU RNs - available Nov');
    expect(el.querySelector('[data-testid="hotlist-subtitle"]')?.textContent).toContain('3 entries: 2 candidates, 1 job');
    expect(el.querySelector('[data-testid="hotlist-subtitle"]')?.textContent).toContain('Shared with the company');
    const kinds = [...el.querySelectorAll('[data-testid="hotlist-kind-chip"]')].map((k) => k.textContent!.trim());
    expect(kinds).toEqual(['Candidate', 'Job']);
    expect(el.querySelector('app-data-grid')).not.toBeNull();
    expect(el.querySelector('[data-testid="hotlist-summary"]')?.textContent).toContain('2 entries');
  });

  it('links a candidate to the profile and a job to the scorecard', () => {
    const { el } = create();
    const links = [...el.querySelectorAll('a.hotlist-page__name')].map((a) => a.getAttribute('href'));
    expect(links).toEqual(['/candidates/c1', '/jobs/j1/scorecard']);
  });

  it('says so when the list is not there for this person', () => {
    service.items.mockReturnValue(throwError(() => ({ status: 404 })));
    service.get.mockReturnValue(throwError(() => ({ status: 404 })));
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        { provide: ActivatedRoute, useValue: { snapshot: { paramMap: convertToParamMap({ id: 'gone' }) } } },
        { provide: HotlistService, useValue: service },
        { provide: EmailTemplateService, useValue: templates },
        { provide: AuthService, useValue: { hasPermission: () => false } },
        { provide: ConfirmService, useValue: confirm },
        { provide: ToastService, useValue: toast },
      ],
    });
    const fixture = TestBed.createComponent(HotlistDetailComponent);
    fixture.detectChanges();
    expect((fixture.nativeElement as HTMLElement).querySelector('[data-testid="hotlist-not-found"]')).not.toBeNull();
  });

  it('shows the bulk bar once something is ticked, with move and remove for the owner and email for someone who may', () => {
    const { component, fixture, el } = create();
    expect(el.querySelector('[data-testid="hotlist-bulk"]')).toBeNull();

    component.toggle('i1');
    fixture.detectChanges();

    expect(el.querySelector('[data-testid="hotlist-selected"]')?.textContent).toContain('1 selected');
    expect(el.querySelector('[data-testid="hotlist-top"]')).not.toBeNull();
    expect(el.querySelector('[data-testid="hotlist-remove"]')).not.toBeNull();
    expect(el.querySelector('[data-testid="hotlist-template"]')).not.toBeNull();
  });

  it('hides reordering, removal and email from a viewer who owns nothing and may not edit candidates', () => {
    const { component, fixture, el } = create({ list: hotlist({ isOwner: false }), permissions: [Permission.ViewCandidates] });
    expect(el.querySelector('[data-testid="hotlist-edit"]')).toBeNull();

    component.toggle('i1');
    fixture.detectChanges();

    expect(el.querySelector('[data-testid="hotlist-bulk"]')).not.toBeNull();
    expect(el.querySelector('[data-testid="hotlist-top"]')).toBeNull();
    expect(el.querySelector('[data-testid="hotlist-remove"]')).toBeNull();
    expect(el.querySelector('[data-testid="hotlist-template"]')).toBeNull();
    expect(templates.list).not.toHaveBeenCalled();
  });

  it('hides Edit, Delete, reordering and removal from a colleague of a shared list, even one who may edit candidates', () => {
    const { component, fixture, el } = create({ list: hotlist({ isOwner: false }), permissions: [Permission.ViewCandidates, Permission.EditCandidates] });
    expect(el.querySelector('[data-testid="hotlist-edit"]')).toBeNull();
    expect(el.querySelector('[data-testid="hotlist-delete"]')).toBeNull();

    component.toggle('i1');
    fixture.detectChanges();

    for (const id of ['top', 'up', 'down', 'bottom', 'remove']) expect(el.querySelector(`[data-testid="hotlist-${id}"]`)).toBeNull();
    component.move(HotlistMoveDirectionConstants.Top);
    component.removeSelected();
    expect(service.moveItems).not.toHaveBeenCalled();
    expect(service.removeItems).not.toHaveBeenCalled();
  });

  it('moves the ticked entries and reloads the page', () => {
    service.moveItems.mockReturnValue(of(undefined));
    const { component } = create();
    component.toggle('i2');

    component.move(HotlistMoveDirectionConstants.Top);

    expect(service.moveItems).toHaveBeenCalledWith('h1', ['i2'], 'Top');
    expect(service.items).toHaveBeenCalledTimes(2);
    expect(component.outcome()?.text).toBe('Moved 1 entry.');
  });

  it('removes after confirming, clears the selection and lists any entry that failed', async () => {
    service.removeItems.mockReturnValue(of({ succeededCount: 1, failedCount: 1, items: [{ targetId: 'i1', kind: 'Candidate', name: 'Ada', succeeded: true }, { targetId: 'i2', kind: 'Job', name: 'ICU RN', succeeded: false, message: 'Already gone.' }] }));
    confirm.confirm.mockResolvedValueOnce(false).mockResolvedValueOnce(true);
    const { component, fixture, el } = create();
    component.toggle('i1');
    component.toggle('i2');

    await component.removeSelected();
    expect(service.removeItems).not.toHaveBeenCalled();

    await component.removeSelected();
    fixture.detectChanges();

    expect(service.removeItems).toHaveBeenCalledWith('h1', ['i1', 'i2']);
    expect(component.selectedCount()).toBe(0);
    expect(el.querySelector('[data-testid="hotlist-outcome"]')?.textContent).toContain('Removed 1. 1 could not be removed.');
    expect(el.querySelector('[data-testid="hotlist-failures"]')?.textContent).toContain('ICU RN: Already gone.');
  });

  it('emails the chosen template only once one is picked', () => {
    service.email.mockReturnValue(of({ succeededCount: 1, failedCount: 0, items: [] }));
    const { component } = create();
    component.toggle('i1');

    component.sendEmail();
    expect(service.email).not.toHaveBeenCalled();

    component.emailTemplateId.set('e1');
    component.sendEmail();
    expect(service.email).toHaveBeenCalledWith('h1', { itemIds: ['i1'], emailTemplateId: 'e1' });
    expect(component.outcome()?.text).toBe('Emailed 1.');
  });

  it('refuses a bulk call over the server limit', () => {
    const { component } = create();
    for (let i = 0; i < 201; i++) component.toggle(`x${i}`);

    component.move(HotlistMoveDirectionConstants.Up);

    expect(component.overCap()).toBe(true);
    expect(service.moveItems).not.toHaveBeenCalled();
  });

  it('filters by type and goes back to the first page', () => {
    const { component } = create();
    component.pageNumber.set(3);

    component.onKind('Job');

    expect(component.pageNumber()).toBe(1);
    expect(service.items).toHaveBeenLastCalledWith('h1', { kind: 'Job', search: '', pageNumber: 1, pageSize: 10 });
    expect(component.summary()).toContain('match');
  });

  it('opens an entry from the grid and deletes the list after confirming', async () => {
    service.delete.mockReturnValue(of(undefined));
    confirm.confirmDelete.mockResolvedValue(true);
    const { component } = create();
    const router = TestBed.inject(Router);
    const navigate = vi.spyOn(router, 'navigate').mockResolvedValue(true);

    component.open(item());
    expect(navigate).toHaveBeenCalledWith(['/candidates', 'c1']);

    await component.deleteList();
    expect(service.delete).toHaveBeenCalledWith('h1');
    expect(navigate).toHaveBeenLastCalledWith(['/hotlists']);
  });
});
