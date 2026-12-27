import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { environment } from '../../../environments/environment';
import { WorkflowService } from './workflow.service';

describe('WorkflowService', () => {
  const base = environment.apiBaseUrl;
  let service: WorkflowService;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    service = TestBed.inject(WorkflowService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  const pl = `${base}/pipelines`;

  it('listForPipeline unwraps items', () => {
    let result: unknown;
    service.listForPipeline('p1').subscribe((r) => (result = r));
    const req = http.expectOne(`${pl}/p1/transitions`);
    expect(req.request.method).toBe('GET');
    req.flush({ items: [{ id: 't1' }] });
    expect(result).toEqual([{ id: 't1' }]);
  });

  it('transition CRUD routes', () => {
    service.createTransition('p1', { a: 1 } as never).subscribe();
    let req = http.expectOne(`${pl}/p1/transitions`);
    expect(req.request.method).toBe('POST');
    expect(req.request.body).toEqual({ a: 1 });
    req.flush({});

    service.updateTransition('t1', { a: 2 } as never).subscribe();
    req = http.expectOne(`${pl}/transitions/t1`);
    expect(req.request.method).toBe('PUT');
    expect(req.request.body).toEqual({ a: 2 });
    req.flush({});

    service.deleteTransition('t1').subscribe();
    req = http.expectOne(`${pl}/transitions/t1`);
    expect(req.request.method).toBe('DELETE');
    req.flush(null);
  });

  it('rule CRUD routes', () => {
    service.addRule('t1', { a: 1 } as never).subscribe();
    let req = http.expectOne(`${pl}/transitions/t1/rules`);
    expect(req.request.method).toBe('POST');
    expect(req.request.body).toEqual({ a: 1 });
    req.flush({});

    service.updateRule('r1', { a: 2 } as never).subscribe();
    req = http.expectOne(`${pl}/rules/r1`);
    expect(req.request.method).toBe('PUT');
    req.flush({});

    service.deleteRule('r1').subscribe();
    req = http.expectOne(`${pl}/rules/r1`);
    expect(req.request.method).toBe('DELETE');
    req.flush(null);
  });

  it('effect CRUD routes', () => {
    service.addEffect('t1', { a: 1 } as never).subscribe();
    let req = http.expectOne(`${pl}/transitions/t1/effects`);
    expect(req.request.method).toBe('POST');
    expect(req.request.body).toEqual({ a: 1 });
    req.flush({});

    service.updateEffect('e1', { a: 2 } as never).subscribe();
    req = http.expectOne(`${pl}/effects/e1`);
    expect(req.request.method).toBe('PUT');
    req.flush({});

    service.deleteEffect('e1').subscribe();
    req = http.expectOne(`${pl}/effects/e1`);
    expect(req.request.method).toBe('DELETE');
    req.flush(null);
  });

  it('propagates server errors', () => {
    let status = 0;
    service.createTransition('p1', {} as never).subscribe({ error: (e) => (status = e.status) });
    http.expectOne(`${pl}/p1/transitions`).flush({ message: 'bad' }, { status: 400, statusText: 'BR' });
    expect(status).toBe(400);
  });
});
