import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { environment } from '../../../environments/environment';
import { CandidateService } from './candidate.service';

describe('CandidateService (features/candidates)', () => {
  const base = `${environment.apiBaseUrl}/candidates`;
  let service: CandidateService;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    service = TestBed.inject(CandidateService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('get requests the candidate by id', () => {
    service.get('c1').subscribe();
    const req = http.expectOne(`${base}/c1`);
    expect(req.request.method).toBe('GET');
    req.flush({});
  });

  it('update PUTs the full payload', () => {
    const payload = { firstName: 'A', lastName: 'B' };
    service.update('c1', payload).subscribe();
    const req = http.expectOne(`${base}/c1`);
    expect(req.request.method).toBe('PUT');
    expect(req.request.body).toEqual(payload);
    req.flush({});
  });

  it('getNotes and getTimeline unwrap the items envelope', () => {
    let notes: unknown;
    let timeline: unknown;
    service.getNotes('c1').subscribe((r) => (notes = r));
    service.getTimeline('c1').subscribe((r) => (timeline = r));
    http.expectOne(`${base}/c1/notes`).flush({ items: [{ id: 'n' }] });
    http.expectOne(`${base}/c1/timeline`).flush({ items: [{ description: 'e' }] });
    expect(notes).toEqual([{ id: 'n' }]);
    expect(timeline).toEqual([{ description: 'e' }]);
  });

  it('addNote POSTs the body', () => {
    service.addNote('c1', 'hi').subscribe();
    const req = http.expectOne(`${base}/c1/notes`);
    expect(req.request.method).toBe('POST');
    expect(req.request.body).toEqual({ body: 'hi' });
    req.flush({});
  });

  it('addTag POSTs the tag', () => {
    service.addTag('c1', 'vip').subscribe();
    const req = http.expectOne(`${base}/c1/tags`);
    expect(req.request.method).toBe('POST');
    expect(req.request.body).toEqual({ tag: 'vip' });
    req.flush({});
  });

  it('removeTag URL-encodes the tag segment', () => {
    service.removeTag('c1', 'a/b&c').subscribe();
    const req = http.expectOne(`${base}/c1/tags/${encodeURIComponent('a/b&c')}`);
    expect(req.request.method).toBe('DELETE');
    req.flush({});
  });

  it('uploadResume sends multipart form data with field "file"', () => {
    const file = new File(['x'], 'r.pdf');
    service.uploadResume('c1', file).subscribe();
    const req = http.expectOne(`${base}/c1/resume`);
    expect(req.request.method).toBe('POST');
    expect(req.request.body).toBeInstanceOf(FormData);
    expect((req.request.body as FormData).get('file')).toBeInstanceOf(File);
    req.flush({});
  });

  it('downloadResume requests a blob', () => {
    service.downloadResume('c1').subscribe();
    const req = http.expectOne(`${base}/c1/resume`);
    expect(req.request.method).toBe('GET');
    expect(req.request.responseType).toBe('blob');
    req.flush(new Blob(['x']));
  });
});
