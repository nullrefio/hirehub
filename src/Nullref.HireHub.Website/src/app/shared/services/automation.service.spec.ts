import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { environment } from '../../../environments/environment';
import { AutomationService } from './automation.service';

describe('AutomationService', () => {
  const base = environment.apiBaseUrl;
  let service: AutomationService;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    service = TestBed.inject(AutomationService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('list sends default paging and omits unset filters', () => {
    service.list().subscribe();
    const req = http.expectOne((r) => r.url === `${base}/automations`);
    expect(req.request.method).toBe('GET');
    expect(req.request.params.get('pageNumber')).toBe('1');
    expect(req.request.params.get('pageSize')).toBe('10');
    for (const k of ['search', 'jobId', 'triggerKind', 'isActive']) {
      expect(req.request.params.has(k)).toBe(false);
    }
    req.flush({});
  });

  it('list sends every filter when provided, including isActive=false', () => {
    service.list('q', 2, 10, 'j1', 'StageEntered' as never, false).subscribe();
    const req = http.expectOne((r) => r.url === `${base}/automations`);
    expect(req.request.params.get('search')).toBe('q');
    expect(req.request.params.get('pageNumber')).toBe('2');
    expect(req.request.params.get('pageSize')).toBe('10');
    expect(req.request.params.get('jobId')).toBe('j1');
    expect(req.request.params.get('triggerKind')).toBe('StageEntered');
    expect(req.request.params.get('isActive')).toBe('false');
    req.flush({});
  });

  it('get / create / update / delete hit the rule routes', () => {
    service.get('r1').subscribe();
    expect(http.expectOne(`${base}/automations/r1`).request.method).toBe('GET');

    service.create({ name: 'n' } as never).subscribe();
    let req = http.expectOne(`${base}/automations`);
    expect(req.request.method).toBe('POST');
    expect(req.request.body).toEqual({ name: 'n' });

    service.update('r1', { name: 'm' } as never).subscribe();
    req = http.expectOne(`${base}/automations/r1`);
    expect(req.request.method).toBe('PUT');
    expect(req.request.body).toEqual({ name: 'm' });

    service.delete('r1').subscribe();
    req = http.expectOne(`${base}/automations/r1`);
    expect(req.request.method).toBe('DELETE');
    http.match(() => true).forEach((r) => r.flush({}));
  });

  it('action methods hit the action routes', () => {
    service.addAction('r1', { a: 1 } as never).subscribe();
    let req = http.expectOne(`${base}/automations/r1/actions`);
    expect(req.request.method).toBe('POST');
    expect(req.request.body).toEqual({ a: 1 });
    req.flush({});

    service.updateAction('a1', { a: 2 } as never).subscribe();
    req = http.expectOne(`${base}/automations/actions/a1`);
    expect(req.request.method).toBe('PUT');
    req.flush({});

    service.deleteAction('a1').subscribe();
    req = http.expectOne(`${base}/automations/actions/a1`);
    expect(req.request.method).toBe('DELETE');
    req.flush(null);
  });

  it('listRuns sends paging params only', () => {
    service.listRuns('r1', 3, 5).subscribe();
    const req = http.expectOne((r) => r.url === `${base}/automations/r1/runs`);
    expect(req.request.params.get('pageNumber')).toBe('3');
    expect(req.request.params.get('pageSize')).toBe('5');
    expect(req.request.params.keys().length).toBe(2);
    req.flush({});
  });
});
