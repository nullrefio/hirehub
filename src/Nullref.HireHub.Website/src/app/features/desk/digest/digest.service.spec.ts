import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { environment } from '../../../../environments/environment';
import { DigestChannelConstants } from '../../../api/models/digest-channel-constants';
import { DigestSectionConstants } from '../../../api/models/digest-section-constants';
import { DigestService, SaveDigestPayload } from './digest.service';

const payload: SaveDigestPayload = {
  dayOfWeek: 1, hour: 8, timeZone: 'UTC', channel: DigestChannelConstants.Email, chatChannelId: null, sections: [DigestSectionConstants.Desk], isActive: true,
};

describe('DigestService (Chunk 63d)', () => {
  function setup() {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    return { service: TestBed.inject(DigestService), http: TestBed.inject(HttpTestingController) };
  }

  it('unwraps the list', () => {
    const { service, http } = setup();
    let result: unknown;
    service.list().subscribe((r) => (result = r));
    const req = http.expectOne(`${environment.apiBaseUrl}/digests`);
    expect(req.request.method).toBe('GET');
    req.flush({ items: [{ id: 'd1' }] });
    expect(result).toEqual([{ id: 'd1' }]);
    http.verify();
  });

  it('reads the options', () => {
    const { service, http } = setup();
    service.options().subscribe();
    const req = http.expectOne(`${environment.apiBaseUrl}/digests/options`);
    expect(req.request.method).toBe('GET');
    req.flush({ channels: [], canIncludeSpread: false, canIncludeQueues: true, maxDigests: 10 });
    http.verify();
  });

  it('POSTs a new digest, PUTs a change, DELETEs and sends now', () => {
    const { service, http } = setup();

    service.create(payload).subscribe();
    const post = http.expectOne(`${environment.apiBaseUrl}/digests`);
    expect(post.request.method).toBe('POST');
    expect(post.request.body).toEqual(payload);
    post.flush({});

    service.update('d1', payload).subscribe();
    const put = http.expectOne(`${environment.apiBaseUrl}/digests/d1`);
    expect(put.request.method).toBe('PUT');
    put.flush({});

    service.delete('d1').subscribe();
    const del = http.expectOne(`${environment.apiBaseUrl}/digests/d1`);
    expect(del.request.method).toBe('DELETE');
    del.flush(null);

    service.sendNow('d1').subscribe();
    const send = http.expectOne(`${environment.apiBaseUrl}/digests/d1/send-now`);
    expect(send.request.method).toBe('POST');
    send.flush({ sent: true });
    http.verify();
  });
});
