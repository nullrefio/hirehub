import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { environment } from '../../../environments/environment';
import { BoardColourService } from './board-colour.service';
import { SavedViewService } from './saved-view.service';

describe('BoardColourService', () => {
  const base = `${environment.apiBaseUrl}/board/color-rules`;
  let service: BoardColourService;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    service = TestBed.inject(BoardColourService);
    http = TestBed.inject(HttpTestingController);
  });
  afterEach(() => http.verify());

  it('list unwraps the items envelope', () => {
    let result: unknown;
    service.list().subscribe((r) => (result = r));
    const req = http.expectOne(base);
    expect(req.request.method).toBe('GET');
    req.flush({ items: [{ id: 'r1' }] });
    expect(result).toEqual([{ id: 'r1' }]);
  });

  it('create POSTs the view and colour', () => {
    service.create({ savedViewId: 'v1', colorKey: 'teal' }).subscribe();
    const req = http.expectOne(base);
    expect(req.request.method).toBe('POST');
    expect(req.request.body).toEqual({ savedViewId: 'v1', colorKey: 'teal' });
    req.flush({});
  });

  it('update PUTs to the rule', () => {
    service.update('r1', { savedViewId: 'v1', colorKey: 'rose' }).subscribe();
    const req = http.expectOne(`${base}/r1`);
    expect(req.request.method).toBe('PUT');
    expect(req.request.body).toEqual({ savedViewId: 'v1', colorKey: 'rose' });
    req.flush({});
  });

  it('delete DELETEs the rule', () => {
    service.delete('r1').subscribe();
    const req = http.expectOne(`${base}/r1`);
    expect(req.request.method).toBe('DELETE');
    req.flush(null);
  });

  it('reorder PUTs every id in order and unwraps the ordered rules', () => {
    let result: unknown;
    service.reorder(['b', 'a']).subscribe((r) => (result = r));
    const req = http.expectOne(`${base}/order`);
    expect(req.request.method).toBe('PUT');
    expect(req.request.body).toEqual({ ruleIds: ['b', 'a'] });
    req.flush({ items: [{ id: 'b' }, { id: 'a' }] });
    expect(result).toEqual([{ id: 'b' }, { id: 'a' }]);
  });
});

describe('SavedViewService', () => {
  it('listBoardViews asks for the TicketBoard subject and unwraps the items', () => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    const service = TestBed.inject(SavedViewService);
    const http = TestBed.inject(HttpTestingController);
    let result: unknown;
    service.listBoardViews().subscribe((r) => (result = r));
    const req = http.expectOne((r) => r.url === `${environment.apiBaseUrl}/saved-views`);
    expect(req.request.params.get('subject')).toBe('TicketBoard');
    req.flush({ items: [{ id: 'v1' }] });
    expect(result).toEqual([{ id: 'v1' }]);
    http.verify();
  });
});
