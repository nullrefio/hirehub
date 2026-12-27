import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { environment } from '../../../environments/environment';
import { SetupService } from './setup.service';

describe('SetupService', () => {
  it('status GETs /setup/status', () => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    const service = TestBed.inject(SetupService);
    const http = TestBed.inject(HttpTestingController);

    let result: unknown;
    service.status().subscribe((r) => (result = r));
    const req = http.expectOne(`${environment.apiBaseUrl}/setup/status`);
    expect(req.request.method).toBe('GET');
    req.flush({ companyProfileDone: true });
    expect(result).toEqual({ companyProfileDone: true });
    http.verify();
  });
});
