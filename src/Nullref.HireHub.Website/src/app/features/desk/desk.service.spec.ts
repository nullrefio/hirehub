import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { environment } from '../../../environments/environment';
import { DeskService } from './desk.service';
import { makeModel } from './desk-fixtures';

describe('DeskService', () => {
  function setup() {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    return { service: TestBed.inject(DeskService), http: TestBed.inject(HttpTestingController) };
  }

  it('GETs desk/me with the browser time zone', () => {
    const { service, http } = setup();
    let result: unknown;
    service.get('Europe/London').subscribe((m) => (result = m));
    const req = http.expectOne((r) => r.url === `${environment.apiBaseUrl}/desk/me`);
    expect(req.request.method).toBe('GET');
    expect(req.request.params.get('timeZone')).toBe('Europe/London');
    req.flush(makeModel());
    expect(result).toEqual(makeModel());
    http.verify();
  });

  it('leaves the time zone off when there is none', () => {
    const { service, http } = setup();
    service.get(null).subscribe();
    const req = http.expectOne((r) => r.url === `${environment.apiBaseUrl}/desk/me`);
    expect(req.request.params.has('timeZone')).toBe(false);
    req.flush(makeModel());
    http.verify();
  });
});
