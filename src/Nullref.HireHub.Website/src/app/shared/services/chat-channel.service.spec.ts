import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { environment } from '../../../environments/environment';
import { ChatEventKindConstants } from '../../api/models/chat-event-kind-constants';
import { ChatProviderConstants } from '../../api/models/chat-provider-constants';
import { ChatChannelService } from './chat-channel.service';

describe('ChatChannelService', () => {
  const base = `${environment.apiBaseUrl}/chat-channels`;
  const payload = {
    name: 'Recruiting',
    provider: ChatProviderConstants.Slack,
    webhookUrl: 'https://hooks.slack.com/services/T/B/x',
    events: [ChatEventKindConstants.NewApplication],
    includeCandidateNames: true,
    isActive: true,
  };
  let service: ChatChannelService;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    service = TestBed.inject(ChatChannelService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('list unwraps the items envelope', () => {
    let result: unknown;
    service.list().subscribe((r) => (result = r));
    const req = http.expectOne(base);
    expect(req.request.method).toBe('GET');
    req.flush({ items: [{ id: 'a' }] });
    expect(result).toEqual([{ id: 'a' }]);
  });

  it('create POSTs the payload', () => {
    service.create(payload).subscribe();
    const req = http.expectOne(base);
    expect(req.request.method).toBe('POST');
    expect(req.request.body).toEqual(payload);
    req.flush({ id: 'a' });
  });

  it('update PUTs to the id', () => {
    service.update('a', payload).subscribe();
    const req = http.expectOne(`${base}/a`);
    expect(req.request.method).toBe('PUT');
    req.flush({ id: 'a' });
  });

  it('delete DELETEs the id', () => {
    service.delete('a').subscribe();
    const req = http.expectOne(`${base}/a`);
    expect(req.request.method).toBe('DELETE');
    req.flush(null);
  });

  it('test POSTs to /{id}/test', () => {
    let result: unknown;
    service.test('a').subscribe((r) => (result = r));
    const req = http.expectOne(`${base}/a/test`);
    expect(req.request.method).toBe('POST');
    req.flush({ succeeded: true, channel: { id: 'a' } });
    expect(result).toEqual({ succeeded: true, channel: { id: 'a' } });
  });
});
