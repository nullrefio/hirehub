import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { environment } from '../../../environments/environment';
import { SavedViewService } from './saved-view.service';

describe('SavedViewService', () => {
  const base = environment.apiBaseUrl;
  let service: SavedViewService;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    service = TestBed.inject(SavedViewService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('lists the board views and unwraps the items envelope', () => {
    let result: unknown;
    service.listBoardViews().subscribe((r) => (result = r));
    const req = http.expectOne((r) => r.url === `${base}/saved-views`);
    expect(req.request.params.get('subject')).toBe('TicketBoard');
    req.flush({ items: [{ id: 'v1' }] });
    expect(result).toEqual([{ id: 'v1' }]);
  });

  it('saves the grid columns and sort with PUT /saved-views/{id}/grid-state', () => {
    let result: unknown;
    service.saveGridState('v1', { columns: ['candidate', 'job'], sort: 'job:asc' }).subscribe((r) => (result = r));
    const req = http.expectOne(`${base}/saved-views/v1/grid-state`);
    expect(req.request.method).toBe('PUT');
    expect(req.request.body).toEqual({ columns: ['candidate', 'job'], sort: 'job:asc' });
    req.flush({ id: 'v1', gridColumns: ['candidate', 'job'], gridSort: 'job:asc' });
    expect(result).toEqual({ id: 'v1', gridColumns: ['candidate', 'job'], gridSort: 'job:asc' });
  });

  it('clears the saved columns and sort with nulls', () => {
    service.saveGridState('v1', { columns: null, sort: null }).subscribe();
    const req = http.expectOne(`${base}/saved-views/v1/grid-state`);
    expect(req.request.body).toEqual({ columns: null, sort: null });
    req.flush({ id: 'v1' });
  });
});
