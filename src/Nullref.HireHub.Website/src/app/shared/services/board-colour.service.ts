import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, map } from 'rxjs';
import { environment } from '../../../environments/environment';
import { BoardColourRule, SaveBoardColourRulePayload } from '../models/board-colour';

/** The board's company colour rules (Chunk 52d; ManageCompanySettings). The board itself reads them, read-only, through
 * TicketService.getBoardColourSettings(). Errors carry the server's message (400 private view / bad colour / limit, 409 view in use). */
@Injectable({ providedIn: 'root' })
export class BoardColourService {
  private readonly http = inject(HttpClient);
  private readonly base = `${environment.apiBaseUrl}/board/color-rules`;

  list(): Observable<BoardColourRule[]> {
    return this.http.get<{ items: BoardColourRule[] }>(this.base).pipe(map((r) => r.items));
  }

  create(payload: SaveBoardColourRulePayload): Observable<BoardColourRule> {
    return this.http.post<BoardColourRule>(this.base, payload);
  }

  update(id: string, payload: SaveBoardColourRulePayload): Observable<BoardColourRule> {
    return this.http.put<BoardColourRule>(`${this.base}/${id}`, payload);
  }

  delete(id: string): Observable<void> {
    return this.http.delete<void>(`${this.base}/${id}`);
  }

  /** PUT /board/color-rules/order: every rule id exactly once, first = highest priority. Returns the rules in the new order. */
  reorder(ruleIds: string[]): Observable<BoardColourRule[]> {
    return this.http.put<{ items: BoardColourRule[] }>(`${this.base}/order`, { ruleIds }).pipe(map((r) => r.items));
  }
}
