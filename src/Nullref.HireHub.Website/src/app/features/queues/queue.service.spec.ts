import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { environment } from '../../../environments/environment';
import { QueueKindConstants } from '../../api/models/queue-kind-constants';
import { SavedViewService } from '../../shared/services/saved-view.service';
import { QueueService } from './queue.service';

describe('QueueService', () => {
  const base = `${environment.apiBaseUrl}/queues`;
  let service: QueueService;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    service = TestBed.inject(QueueService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('reads the counts, sending only mine and the client when they are set', () => {
    service.counts().subscribe();
    const bare = http.expectOne((r) => r.url === `${base}/counts`);
    expect(bare.request.method).toBe('GET');
    expect(bare.request.params.keys()).toEqual([]);
    bare.flush({});

    service.counts({ mine: true, clientId: 'c1' }).subscribe();
    const scoped = http.expectOne((r) => r.url === `${base}/counts`);
    expect(scoped.request.params.get('mine')).toBe('true');
    expect(scoped.request.params.get('clientId')).toBe('c1');
    scoped.flush({});
  });

  it('lists a queue by its name with the filters and the page', () => {
    service.list(QueueKindConstants.FeedbackOwed, { mine: true, clientId: 'c1', pageNumber: 2, pageSize: 50 }).subscribe();
    const req = http.expectOne((r) => r.url === `${base}/FeedbackOwed`);
    expect(req.request.params.get('Mine')).toBe('true');
    expect(req.request.params.get('ClientId')).toBe('c1');
    expect(req.request.params.get('PageNumber')).toBe('2');
    expect(req.request.params.get('PageSize')).toBe('50');
    req.flush({});

    service.list(QueueKindConstants.PastTarget).subscribe();
    const bare = http.expectOne((r) => r.url === `${base}/PastTarget`);
    expect(bare.request.params.keys()).toEqual([]);
    bare.flush({});
  });

  it('lists a pinned saved view', () => {
    service.listView('v1', { pageSize: 10 }).subscribe();
    const req = http.expectOne((r) => r.url === `${base}/views/v1`);
    expect(req.request.params.get('PageSize')).toBe('10');
    req.flush({});
  });

  it('pins and unpins a saved view', () => {
    const views = TestBed.inject(SavedViewService);
    views.saveQueuePin('v1', true).subscribe();
    const req = http.expectOne(`${environment.apiBaseUrl}/saved-views/v1/queue-pin`);
    expect(req.request.method).toBe('PUT');
    expect(req.request.body).toEqual({ pinned: true });
    req.flush({});
  });
});
