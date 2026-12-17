import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';

import { AuthService } from '../auth/auth.service';
import {
  AnswerResult,
  ArchiveEdition,
  ArchiveEditionPage,
  Article,
  ClosingSummary,
  Edition,
  LibraryItem,
  OpenedSession,
  ReadingStatus,
  SearchResponse,
} from './reading.models';

/** Vida máxima de una respuesta adelantada sin consumir: después se vuelve a pedir. */
const PREFETCH_TTL_MS = 10_000;

@Injectable({ providedIn: 'root' })
export class ReadingApi {
  private readonly http = inject(HttpClient);
  private readonly auth = inject(AuthService);
  private readonly prefetched = new Map<string, { at: number; value: Promise<unknown> }>();

  edition(): Promise<Edition> {
    return this.take('edition', () =>
      firstValueFrom(this.http.get<Edition>('/api/v1/editions/current')),
    );
  }

  article(slug: string): Promise<Article> {
    return this.take(`article:${slug}`, () =>
      firstValueFrom(
        this.http.get<Article>(`/api/v1/editions/current/articles/${encodeURIComponent(slug)}`),
      ),
    );
  }

  /**
   * Adelanta la edición (o un artículo) mientras se descarga el código de la ruta (docs/UX_UI.md
   * §7): la página consume esa misma respuesta una sola vez. Leer no descuenta tiempo; solo la sesión.
   */
  prefetch(slug?: string | null): void {
    const value = slug ? this.article(slug) : this.edition();
    value.catch(() => undefined);
    this.prefetched.set(slug ? `article:${slug}` : 'edition', { at: Date.now(), value });
  }

  private take<T>(key: string, load: () => Promise<T>): Promise<T> {
    const hit = this.prefetched.get(key);
    this.prefetched.delete(key);
    return hit && Date.now() - hit.at < PREFETCH_TTL_MS ? (hit.value as Promise<T>) : load();
  }

  archiveEditions(cursor?: string | null): Promise<ArchiveEditionPage> {
    const params = cursor ? new HttpParams().set('cursor', cursor) : undefined;
    return firstValueFrom(
      this.http.get<ArchiveEditionPage>('/api/v1/archive/editions', { params }),
    );
  }

  archiveEdition(date: string): Promise<ArchiveEdition> {
    return firstValueFrom(
      this.http.get<ArchiveEdition>(`/api/v1/archive/editions/${encodeURIComponent(date)}`),
    );
  }

  archiveArticle(slug: string): Promise<Article> {
    return firstValueFrom(
      this.http.get<Article>(`/api/v1/archive/articles/${encodeURIComponent(slug)}`),
    );
  }

  search(query: string, category?: string | null): Promise<SearchResponse> {
    let params = new HttpParams().set('q', query);
    if (category) params = params.set('category', category);
    return firstValueFrom(this.http.get<SearchResponse>('/api/v1/search', { params }));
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
