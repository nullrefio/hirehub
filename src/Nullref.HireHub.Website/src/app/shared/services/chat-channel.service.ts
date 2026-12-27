import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, map } from 'rxjs';
import { environment } from '../../../environments/environment';
import { ChatChannel, ChatChannelTestResult, SaveChatChannelPayload } from '../models/chat-channel';

/** Real routes (ChatChannelController, Chunk 50b): GET/POST /chat-channels, GET/PUT/DELETE
 * /chat-channels/{id}, POST /chat-channels/{id}/test. Reads need ManageCompanySettings or
 * ManageAutomations; writes and the test need ManageCompanySettings. */
@Injectable({ providedIn: 'root' })
export class ChatChannelService {
  private readonly http = inject(HttpClient);

  /** The list is wrapped server-side in a ListItemsModel ({ items }), unwrapped here. */
  list(): Observable<ChatChannel[]> {
    return this.http
      .get<{ items: ChatChannel[] }>(`${environment.apiBaseUrl}/chat-channels`)
      .pipe(map((r) => r.items));
  }

  create(payload: SaveChatChannelPayload): Observable<ChatChannel> {
    return this.http.post<ChatChannel>(`${environment.apiBaseUrl}/chat-channels`, payload);
  }

  update(id: string, payload: SaveChatChannelPayload): Observable<ChatChannel> {
    return this.http.put<ChatChannel>(`${environment.apiBaseUrl}/chat-channels/${id}`, payload);
  }

  delete(id: string): Observable<void> {
    return this.http.delete<void>(`${environment.apiBaseUrl}/chat-channels/${id}`);
  }

  /** Posts one real test message now and records the outcome on the channel. */
  test(id: string): Observable<ChatChannelTestResult> {
    return this.http.post<ChatChannelTestResult>(`${environment.apiBaseUrl}/chat-channels/${id}/test`, {});
  }
}
