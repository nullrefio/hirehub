import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../../../environments/environment';
import { Company } from '../../../shared/models/company';

@Injectable({ providedIn: 'root' })
export class CompanyService {
  private readonly http = inject(HttpClient);

  get(): Observable<Company> {
    return this.http.get<Company>(`${environment.apiBaseUrl}/company`);
  }

  update(company: Company): Observable<Company> {
    return this.http.put<Company>(`${environment.apiBaseUrl}/company`, company);
  }
}
