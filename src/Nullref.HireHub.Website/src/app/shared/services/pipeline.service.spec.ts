import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { environment } from '../../../environments/environment';
import { SessionCache } from '../../core/auth/session-cache';
import { PipelineService } from './pipeline.service';

describe('PipelineService', () => {
  const base = environment.apiBaseUrl;
  let service: PipelineService;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    service = TestBed.inject(PipelineService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('list unwraps items and caches the request across subscribers', () => {
    const results: unknown[] = [];
    service.list().subscribe((r) => results.push(r));
    service.list().subscribe((r) => results.push(r));
    const req = http.expectOne(`${base}/pipelines`);
    expect(req.request.method).toBe('GET');
    req.flush({ items: [{ id: 'p1' }] });
    expect(results).toEqual([[{ id: 'p1' }], [{ id: 'p1' }]]);
    service.list().subscribe((r) => results.push(r));
    expect(results.length).toBe(3);
  });

  it('refetches after SessionCache.clearAll (new session / tenant)', () => {
    service.list().subscribe();
    http.expectOne(`${base}/pipelines`).flush({ items: [{ id: 'p1' }] });

    TestBed.inject(SessionCache).clearAll();

    const results: unknown[] = [];
    service.list().subscribe((r) => results.push(r));
    http.expectOne(`${base}/pipelines`).flush({ items: [{ id: 'p2' }] });
    expect(results).toEqual([[{ id: 'p2' }]]);
  });

  it('templates unwraps the items envelope (Chunk 48)', () => {
    let result: unknown;
    service.templates().subscribe((r) => (result = r));
    const req = http.expectOne(`${base}/pipelines/templates`);
    expect(req.request.method).toBe('GET');
    req.flush({ items: [{ key: 'general' }] });
    expect(result).toEqual([{ key: 'general' }]);
  });

  it('createFromTemplate POSTs the payload and drops the cached pipeline list', () => {
    service.list().subscribe();
    http.expectOne(`${base}/pipelines`).flush({ items: [{ id: 'p1' }] });

    let created: unknown;
    service.createFromTemplate({ templateKey: 'hourly', makeDefault: true }).subscribe((r) => (created = r));
    const req = http.expectOne(`${base}/pipelines/from-template`);
    expect(req.request.method).toBe('POST');
    expect(req.request.body).toEqual({ templateKey: 'hourly', makeDefault: true });
    req.flush({ id: 'p2' });
    expect(created).toEqual({ id: 'p2' });

    const results: unknown[] = [];
    service.list().subscribe((r) => results.push(r));
    http.expectOne(`${base}/pipelines`).flush({ items: [{ id: 'p1' }, { id: 'p2' }] });
    expect(results).toEqual([[{ id: 'p1' }, { id: 'p2' }]]);
  });

  it('workflow GETs /pipelines/{id}/workflow, caches per pipeline, and retries after a failure', () => {
    const wf = { pipelineId: 'p1', pipelineName: 'P', stages: [], transitions: [] };
    const results: unknown[] = [];
    service.workflow('p1').subscribe({ error: () => results.push('err') });
    http.expectOne(`${base}/pipelines/p1/workflow`).flush('boom', { status: 500, statusText: 'x' });
    expect(results).toEqual(['err']);

    service.workflow('p1').subscribe((r) => results.push(r));
    service.workflow('p1').subscribe((r) => results.push(r));
    const req = http.expectOne(`${base}/pipelines/p1/workflow`);
    expect(req.request.method).toBe('GET');
    req.flush(wf);
    expect(results).toEqual(['err', wf, wf]);
  });

  it('updateStage PUTs the whole stage with the new limits and drops the cached pipeline list (Chunk 52c)', () => {
    service.list().subscribe();
    http.expectOne(`${base}/pipelines`).flush({ items: [] });

    const stage = {
      id: 's1',
      pipelineId: 'p1',
      name: 'Interview',
      candidateFacingName: null,
      ordinal: 2,
      kind: 'Active',
      milestone: 5,
      isSelectionProcedure: true,
      targetDays: 7,
    } as unknown as Parameters<PipelineService['updateStage']>[0];
    const results: unknown[] = [];
    service.updateStage(stage, { minTickets: 1, maxTickets: 3 }).subscribe((r) => results.push(r));
    const req = http.expectOne(`${base}/pipelines/stages/s1`);
    expect(req.request.method).toBe('PUT');
    expect(req.request.body).toEqual({
      name: 'Interview',
      candidateFacingName: null,
      kind: 'Active',
      milestone: 5,
      isSelectionProcedure: true,
      targetDays: 7,
      minTickets: 1,
      maxTickets: 3,
    });
    req.flush({ ...stage, minTickets: 1, maxTickets: 3 });
    expect(results).toHaveLength(1);

    service.list().subscribe();
    http.expectOne(`${base}/pipelines`).flush({ items: [] });
  });

  it('updateStage sends null limits to clear them', () => {
    const stage = { id: 's2', name: 'Offer', kind: 'Active', milestone: 7, isSelectionProcedure: false } as unknown as Parameters<PipelineService['updateStage']>[0];
    service.updateStage(stage, { minTickets: null, maxTickets: null }).subscribe();
    const req = http.expectOne(`${base}/pipelines/stages/s2`);
    expect(req.request.body.minTickets).toBeNull();
    expect(req.request.body.maxTickets).toBeNull();
    expect(req.request.body.targetDays).toBeNull();
    req.flush({});
  });
});
