import { TestBed } from '@angular/core/testing';
import { of, throwError } from 'rxjs';
import { HotlistModel } from '../../api/models/hotlist-model';
import { SavedViewShareScopeConstants } from '../../api/models/saved-view-share-scope-constants';
import { ToastService } from '../../shared/notifications/toast.service';
import { HotlistFormDialogComponent } from './hotlist-form-dialog';
import { HotlistService } from './hotlist.service';

const saved: HotlistModel = { id: 'h1', name: 'Hot', ownerUserId: 'u1', shareScope: SavedViewShareScopeConstants.Private, isOwner: true, candidateCount: 0, jobCount: 0, clientContactCount: 0, itemCount: 0, modifiedTimestamp: '2026-10-09T10:00:00Z' };

describe('HotlistFormDialogComponent', () => {
  const service = { create: vi.fn(), update: vi.fn() };
  const toast = { success: vi.fn(), error: vi.fn() };

  function create(hotlist: HotlistModel | null = null) {
    TestBed.configureTestingModule({ providers: [{ provide: HotlistService, useValue: service }, { provide: ToastService, useValue: toast }] });
    const fixture = TestBed.createComponent(HotlistFormDialogComponent);
    fixture.componentInstance.hotlist = hotlist;
    fixture.detectChanges();
    return fixture.componentInstance;
  }

  beforeEach(() => {
    service.create.mockReset();
    service.update.mockReset();
    toast.success.mockReset();
  });

  it('needs a name before it creates', () => {
    const c = create();
    c.submit();
    expect(c.nameError()).toBe('Enter a name.');
    expect(service.create).not.toHaveBeenCalled();
  });

  it('creates a private list by default and reports it saved', () => {
    service.create.mockReturnValue(of(saved));
    const c = create();
    const out = vi.fn();
    c.saved.subscribe(out);
    c.form.patchValue({ name: ' Hot ', description: ' ' });

    c.submit();

    expect(service.create).toHaveBeenCalledWith({ name: 'Hot', description: null, shareScope: SavedViewShareScopeConstants.Private });
    expect(out).toHaveBeenCalledWith(saved);
    expect(toast.success).toHaveBeenCalledWith('Hotlist created.');
  });

  it('fills the form to edit and sends an update', () => {
    service.update.mockReturnValue(of(saved));
    const c = create({ ...saved, description: 'Call first', shareScope: SavedViewShareScopeConstants.Tenant });
    expect(c.form.getRawValue()).toEqual({ name: 'Hot', description: 'Call first', shareScope: SavedViewShareScopeConstants.Tenant });

    c.submit();

    expect(service.update).toHaveBeenCalledWith('h1', { name: 'Hot', description: 'Call first', shareScope: SavedViewShareScopeConstants.Tenant });
  });

  it('keeps the dialog open with the server message when saving fails', () => {
    service.create.mockReturnValue(throwError(() => ({ status: 409, error: { message: 'Name taken.' } })));
    const c = create();
    c.form.patchValue({ name: 'Dup' });

    c.submit();

    expect(c.saving()).toBe(false);
    expect(c.error()).toBeTruthy();
  });
});
