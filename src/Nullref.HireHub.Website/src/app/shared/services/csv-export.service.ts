import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, from, map, switchMap, throwError } from 'rxjs';
import { catchError } from 'rxjs/operators';
import { environment } from '../../../environments/environment';
import { ExportParams, exportFallbackName, filenameFromDisposition, readBlobError, toHttpParams } from '../utils/csv-export';
import { downloadBlob } from '../utils/file-download';

/**
 * Chunk 59c: the one place the app downloads a server-built CSV (GET tickets/grid/export, candidates/export, submittals/export, analytics/export). The export is fetched as a blob with the viewer's
 * token (a plain link could not carry it), saved under the name the API gives it (else a dated fallback), and a failure is handed back with its body readable, so a 422 such as "too many rows"
 * reaches the caller's own message extraction. The server writes the audit entry; nothing here is written to the browser's storage.
 */
@Injectable({ providedIn: 'root' })
export class CsvExportService {
  private readonly http = inject(HttpClient);

  /** Downloads `path` (relative to the API base, e.g. `/candidates/export`) with `params` and returns the saved file name. */
  download(path: string, params: ExportParams, fallbackBase: string): Observable<string> {
    return this.http
      .get(`${environment.apiBaseUrl}${path}`, { params: toHttpParams(params), observe: 'response', responseType: 'blob' })
      .pipe(
        map((response) => {
          const name = filenameFromDisposition(response.headers.get('Content-Disposition'), exportFallbackName(fallbackBase));
          downloadBlob(name, response.body ?? new Blob([], { type: 'text/csv' }));
          return name;
        }),
        catchError((err: unknown) => from(readBlobError(err)).pipe(switchMap((readable) => throwError(() => readable)))),
      );
  }
}
