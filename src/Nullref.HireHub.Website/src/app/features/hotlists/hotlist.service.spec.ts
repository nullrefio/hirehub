import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { environment } from '../../../environments/environment';
import { HotlistItemKindConstants } from '../../api/models/hotlist-item-kind-constants';
import { HotlistMoveDirectionConstants } from '../../api/models/hotlist-move-direction-constants';
import { SavedViewShareScopeConstants } from '../../api/models/saved-view-share-scope-constants';
import { HotlistService } from './hotlist.service';

describe('HotlistService', () => {
  const base = `${environment.apiBaseUrl}/hotlists`;
  let service: HotlistService;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    service = TestBed.inject(HotlistService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('unwraps the list of hotlists', () => {
    let result: unknown;
    service.list().subscribe((r) => (result = r));
    const req = http.expectOne(base);
    expect(req.request.method).toBe('GET');
    req.flush({ items: [{ id: 'h1' }] });
    expect(result).toEqual([{ id: 'h1' }]);
  });

  it('gets one hotlist and sends only the item filters that are set', () => {
    service.get('h1').subscribe();
    http.expectOne(`${base}/h1`).flush({});
    service.items('h1', { kind: HotlistItemKindConstants.Job, search: ' icu ', pageNumber: 2, pageSize: 20 }).subscribe();
    const req = http.expectOne((r) => r.url === `${base}/h1/items`);
    expect(req.request.params.get('Kind')).toBe('Job');
    expect(req.request.params.get('Search')).toBe('icu');
    expect(req.request.params.get('PageNumber')).toBe('2');
    expect(req.request.params.get('PageSize')).toBe('20');
    req.flush({});
    service.items('h1').subscribe();
    const bare = http.expectOne((r) => r.url === `${base}/h1/items`);
    expect(bare.request.params.keys().length).toBe(0);
    bare.flush({});
  });

  it('creates, updates and deletes a hotlist', () => {
    const model = { name: 'Hot', description: null, shareScope: SavedViewShareScopeConstants.Tenant };
    service.create(model).subscribe();
    const create = http.expectOne(base);
    expect(create.request.method).toBe('POST');
    expect(create.request.body).toEqual(model);
    create.flush({});
    service.update('h1', model).subscribe();
    expect(http.expectOne(`${base}/h1`).request.method).toBe('PUT');
    http.match(`${base}/h1`).forEach((r) => r.flush({}));
    service.delete('h1').subscribe();
    const del = http.expectOne(`${base}/h1`);
    expect(del.request.method).toBe('DELETE');
    del.flush(null);
  });

  it('adds, removes, moves and emails with the routes the server exposes', () => {
    service.addItems('h1', { ticketIds: ['t1'] }).subscribe();
    const add = http.expectOne(`${base}/h1/items`);
    expect(add.request.method).toBe('POST');
    expect(add.request.body).toEqual({ ticketIds: ['t1'] });
    add.flush({});

    service.removeItems('h1', ['i1']).subscribe();
    const remove = http.expectOne(`${base}/h1/items/remove`);
    expect(remove.request.method).toBe('POST');
    expect(remove.request.body).toEqual({ itemIds: ['i1'] });
    remove.flush({});

    service.moveItems('h1', ['i1'], HotlistMoveDirectionConstants.Top).subscribe();
    const move = http.expectOne(`${base}/h1/items/order`);
    expect(move.request.method).toBe('PUT');
    expect(move.request.body).toEqual({ itemIds: ['i1'], direction: 'Top' });
    move.flush(null);

    service.email('h1', { itemIds: ['i1'], emailTemplateId: 'e1' }).subscribe();
    const email = http.expectOne(`${base}/h1/email`);
    expect(email.request.method).toBe('POST');
    expect(email.request.body).toEqual({ itemIds: ['i1'], emailTemplateId: 'e1' });
    email.flush({});
  });
});
