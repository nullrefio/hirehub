import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { environment } from '../../../../environments/environment';
import { CustomFieldService } from './custom-field.service';

describe('CustomFieldService', () => {
  const url = `${environment.apiBaseUrl}/custom-fields`;
  let service: CustomFieldService;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    service = TestBed.inject(CustomFieldService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('list unwraps items', () => {
    let result: unknown;
    service.list().subscribe((r) => (result = r));
    http.expectOne(url).flush({ items: [{ id: 'f1' }] });
    expect(result).toEqual([{ id: 'f1' }]);
  });

  it('create POSTs the field', () => {
    const field = { name: 'n', type: 'Text', isRequired: false, displayOrder: 0 } as const;
    service.create(field).subscribe();
    const req = http.expectOne(url);
    expect(req.request.method).toBe('POST');
    expect(req.request.body).toEqual(field);
    req.flush({});
  });

  it('update PUTs name, isRequired, displayOrder, isConfidential and ghostText (not type)', () => {
    service
      .update({ id: 'f1', name: 'n', type: 'Text', isRequired: true, displayOrder: 3, ghostText: 'hint', isConfidential: true })
      .subscribe();
    const req = http.expectOne(`${url}/f1`);
    expect(req.request.method).toBe('PUT');
    expect(req.request.body).toEqual({
      name: 'n',
      isRequired: true,
      displayOrder: 3,
      isConfidential: true,
      ghostText: 'hint',
    });
    req.flush({});
  });

  it('update defaults a missing ghostText to null and isConfidential to false', () => {
    service.update({ id: 'f1', name: 'n', type: 'Text', isRequired: false, displayOrder: 0 }).subscribe();
    const req = http.expectOne(`${url}/f1`);
    expect(req.request.body).toEqual({ name: 'n', isRequired: false, displayOrder: 0, isConfidential: false, ghostText: null });
    req.flush({});
  });

  it('delete DELETEs by id', () => {
    service.delete('f1').subscribe();
    const req = http.expectOne(`${url}/f1`);
    expect(req.request.method).toBe('DELETE');
    req.flush(null);
  });
});
