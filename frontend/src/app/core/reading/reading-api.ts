import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';

import { AuthService } from '../auth/auth.service';
import {
  AnswerResult,
  Article,
  ClosingSummary,
  Edition,
  LibraryItem,
  OpenedSession,
  ReadingStatus,
} from './reading.models';

@Injectable({ providedIn: 'root' })
export class ReadingApi {
  private readonly http = inject(HttpClient);
  private readonly auth = inject(AuthService);

  edition(): Promise<Edition> {
    return firstValueFrom(this.http.get<Edition>('/api/v1/editions/current'));
  }

  article(slug: string): Promise<Article> {
    return firstValueFrom(
      this.http.get<Article>(`/api/v1/editions/current/articles/${encodeURIComponent(slug)}`),
    );
  }

  status(): Promise<ReadingStatus> {
    return firstValueFrom(this.http.get<ReadingStatus>('/api/v1/reading/status'));
  }

  closingSummary(): Promise<ClosingSummary> {
    return firstValueFrom(this.http.get<ClosingSummary>('/api/v1/reading/closing-summary'));
  }

  open(articleId: string, clientInstanceId: string): Promise<OpenedSession> {
    return firstValueFrom(
      this.http.post<OpenedSession>('/api/v1/reading-sessions', { articleId, clientInstanceId }),
    );
  }

  heartbeat(
    sessionId: string,
    sequence: number,
    takeOver: boolean,
    reachedEnd: boolean,
  ): Promise<ReadingStatus> {
    return firstValueFrom(
      this.http.post<ReadingStatus>(`/api/v1/reading-sessions/${sessionId}/heartbeats`, {
        sequence,
        takeOver,
        reachedEnd,
      }),
    );
  }

  pause(sessionId: string): Promise<ReadingStatus> {
    return firstValueFrom(
      this.http.post<ReadingStatus>(`/api/v1/reading-sessions/${sessionId}/pause`, null),
    );
  }

  /**
   * Pausa al cerrar u ocultar la página. `sendBeacon` no admite la cabecera Authorization (el token
   * vive solo en memoria), así que se usa `fetch` con `keepalive`, que sobrevive a la descarga.
   */
  pauseOnUnload(sessionId: string): void {
    const token = this.auth.accessToken();
    if (!token || typeof fetch !== 'function') return;
    void fetch(`/api/v1/reading-sessions/${sessionId}/pause`, {
      method: 'POST',
      keepalive: true,
      headers: { Authorization: `Bearer ${token}` },
    }).catch(() => undefined);
  }

  history(): Promise<LibraryItem[]> {
    return firstValueFrom(this.http.get<LibraryItem[]>('/api/v1/me/history'));
  }

  saved(): Promise<LibraryItem[]> {
    return firstValueFrom(this.http.get<LibraryItem[]>('/api/v1/me/saved'));
  }

  save(articleId: string): Promise<unknown> {
    return firstValueFrom(this.http.put(`/api/v1/me/saved/${articleId}`, null));
  }

  unsave(articleId: string): Promise<unknown> {
    return firstValueFrom(this.http.delete(`/api/v1/me/saved/${articleId}`));
  }

  answer(articleId: string, questionId: string, selectedOption: number): Promise<AnswerResult> {
    return firstValueFrom(
      this.http.post<AnswerResult>(`/api/v1/articles/${articleId}/questions/${questionId}/answer`, {
        selectedOption,
      }),
    );
  }
}
