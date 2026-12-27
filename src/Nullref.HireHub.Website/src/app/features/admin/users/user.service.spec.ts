import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { environment } from '../../../../environments/environment';
import { RoleService } from './role.service';
import { UserService } from './user.service';

describe('UserService and RoleService', () => {
  const base = environment.apiBaseUrl;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('UserService.list unwraps items', () => {
    let result: unknown;
    TestBed.inject(UserService).list().subscribe((r) => (result = r));
    http.expectOne(`${base}/users`).flush({ items: [{ userId: 'u1' }] });
    expect(result).toEqual([{ userId: 'u1' }]);
  });

  it('UserService.get / create / update use the users routes', () => {
    const service = TestBed.inject(UserService);
    service.get('u1').subscribe();
    let req = http.expectOne(`${base}/users/u1`);
    expect(req.request.method).toBe('GET');
    req.flush({});

    service.create({ email: 'e' } as never).subscribe();
    req = http.expectOne(`${base}/users`);
    expect(req.request.method).toBe('POST');
    expect(req.request.body).toEqual({ email: 'e' });
    req.flush({});

    service.update('u1', { firstName: 'f' } as never).subscribe();
    req = http.expectOne(`${base}/users/u1`);
    expect(req.request.method).toBe('PUT');
    expect(req.request.body).toEqual({ firstName: 'f' });
    req.flush({});
  });

  it('RoleService.list unwraps items', () => {
    let result: unknown;
    TestBed.inject(RoleService).list().subscribe((r) => (result = r));
    const req = http.expectOne(`${base}/roles`);
    expect(req.request.method).toBe('GET');
    req.flush({ items: [{ id: 'r1' }] });
    expect(result).toEqual([{ id: 'r1' }]);
  });
});
