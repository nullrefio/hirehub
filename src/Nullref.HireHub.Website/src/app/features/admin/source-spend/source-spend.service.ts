import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { SaveSourceSpendModel } from '../../../api/models/save-source-spend-model';
import { SourceSpendCellModel } from '../../../api/models/source-spend-cell-model';
import { SourceSpendGridModel } from '../../../api/models/source-spend-grid-model';
import { SourceSpendService as GeneratedSourceSpendService } from '../../../api/services/source-spend.service';

/**
 * Chunk 69: the Source Spend admin page's calls. A thin hand-written wrapper over the generated client (whose class has the same name, so it is imported under an alias): the page gets plain
 * `grid` / `save` methods. Both routes need ManageSourceSpend and ViewRates (the API answers 403 otherwise).
 */
@Injectable({ providedIn: 'root' })
export class SourceSpendAdminService {
  private readonly api = inject(GeneratedSourceSpendService);

  /** The month by source grid between two first-of-month days. */
  grid(from: string, to: string): Observable<SourceSpendGridModel> {
    return this.api.apiV1SourceSpendGet({ from, to });
  }

  /** Upsert one cell; an amount of null deletes it. */
  save(body: SaveSourceSpendModel): Observable<SourceSpendCellModel> {
    return this.api.apiV1SourceSpendPut({ body });
  }
}
