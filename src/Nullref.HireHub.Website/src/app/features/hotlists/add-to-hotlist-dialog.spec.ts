import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { of, throwError } from 'rxjs';
import { HotlistModel } from '../../api/models/hotlist-model';
import { SavedViewShareScopeConstants } from '../../api/models/saved-view-share-scope-constants';
import { AddToHotlistDialogComponent, NEW_LIST } from './add-to-hotlist-dialog';
import { HotlistService } from './hotlist.service';

const list = (id: string, name: string, isOwner = true): HotlistModel => ({
  id, name, ownerUserId: 'u1', shareScope: SavedViewShareScopeConstants.Private, isOwner, candidateCount: 0, jobCount: 0, clientContactCount: 0, itemCount: 0, modifiedTimestamp: '2026-10-09T10:00:00Z',
});

describe('AddToHotlistDialogComponent', () => {
  const service = { list: vi.fn(), create: vi.fn(), addItems: vi.fn() };

  function create(inputs: Partial<AddToHotlistDialogComponent> = {}) {
    TestBed.configureTestingModule({ providers: [provideRouter([]), { provide: HotlistService, useValue: service }] });
    const fixture = TestBed.createComponent(AddToHotlistDialogComponent);
    Object.assign(fixture.componentInstance, inputs);
    fixture.detectChanges();
    return { fixture, component: fixture.componentInstance, el: fixture.nativeElement as HTMLElement };
  }

  beforeEach(() => Object.values(service).forEach((f) => f.mockReset()));

  it('offers only the lists you own and counts the selection', () => {
    service.list.mockReturnValue(of([list('h1', 'Mine'), list('h2', 'Theirs', false)]));
    const { component, el } = create({ candidateIds: ['c1', 'c2'], ticketIds: ['t1'] });

    expect(component.ownLists().map((l) => l.name)).toEqual(['Mine']);
    expect(component.choice()).toBe('h1');
    expect(el.querySelector('[data-testid="add-hotlist-count"]')?.textContent).toContain('3 entries selected');
  });

  it('adds the selection to the chosen list and shows the outcome with the failed entries', () => {
    service.list.mockReturnValue(of([list('h1', 'Mine')]));
    service.addItems.mockReturnValue(of({ succeededCount: 1, failedCount: 1, items: [{ targetId: 'c1', kind: 'Candidate', name: 'Ada', succeeded: true }, { targetId: 'c2', kind: 'Candidate', name: 'Bo', succeeded: false, message: 'Not allowed.' }] }));
    const { component, fixture, el } = create({ candidateIds: ['c1', 'c2'] });

    component.submit();
    fixture.detectChanges();

    expect(service.addItems).toHaveBeenCalledWith('h1', { candidateIds: ['c1', 'c2'], jobIds: [], clientContactIds: [], ticketIds: [] });
    expect(el.querySelector('[data-testid="add-hotlist-result"]')?.textContent).toContain('Added 1. 1 could not be added. to "Mine".');
    expect(el.querySelector('[data-testid="add-hotlist-failures"]')?.textContent).toContain('Bo: Not allowed.');
  });

  it('creates a new list first, with a name, and then adds to it', () => {
    service.list.mockReturnValue(of([]));
    service.create.mockReturnValue(of(list('h9', 'Hot ICU RNs')));
    service.addItems.mockReturnValue(of({ succeededCount: 1, failedCount: 0, items: [] }));
    const { component } = create({ jobIds: ['j1'] });
    expect(component.choice()).toBe(NEW_LIST);

    component.submit();
    expect(component.nameError()).toBe('Enter a name.');
    expect(service.create).not.toHaveBeenCalled();

    component.newName.set(' Hot ICU RNs ');
    component.shared.set(true);
    component.submit();
    expect(service.create).toHaveBeenCalledWith({ name: 'Hot ICU RNs', description: null, shareScope: SavedViewShareScopeConstants.Tenant });
    expect(service.addItems).toHaveBeenCalledWith('h9', expect.objectContaining({ jobIds: ['j1'] }));
  });

  it('shows the server message when the name is taken', () => {
    service.list.mockReturnValue(of([]));
    service.create.mockReturnValue(throwError(() => ({ status: 409, error: { message: 'You already have a hotlist with that name.' } })));
    const { component } = create({ candidateIds: ['c1'] });
    component.newName.set('Dup');

    component.submit();

    expect(component.saving()).toBe(false);
    expect(component.error()).toBeTruthy();
    expect(service.addItems).not.toHaveBeenCalled();
  });

  it('still lets you start a new list when your lists cannot be loaded', () => {
    service.list.mockReturnValue(throwError(() => new Error('offline')));
    const { component } = create({ candidateIds: ['c1'] });

    expect(component.loading()).toBe(false);
    expect(component.choice()).toBe(NEW_LIST);
    expect(component.error()).toContain('start a new one');
  });
});
