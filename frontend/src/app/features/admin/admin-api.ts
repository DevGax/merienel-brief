import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';

import {
  AdminArticleDetail,
  AdminArticleListItem,
  AdminEditionDetail,
  AdminEditionListItem,
  AdminOverview,
  AdminSettings,
  AdminSourceEntry,
  AdminUser,
  AiStatus,
  ArticleStatus,
  AuditEntry,
  EditArticle,
  EditionSlot,
  EditorialSettingsValues,
  JobRun,
  TriggerResult,
  Page,
  PreparationResult,
  ReviewDecision,
  Role,
  VerifyClaim,
} from './admin.models';

const BASE = '/api/v1/admin';

function params(values: Record<string, string | number | null | undefined>): HttpParams {
  let result = new HttpParams();
  for (const [key, value] of Object.entries(values)) {
    if (value !== null && value !== undefined && value !== '') result = result.set(key, value);
  }
  return result;
}

/** Cliente de la mesa de redacción. Toda escritura queda auditada en el servidor. */
@Injectable({ providedIn: 'root' })
export class AdminApi {
  private readonly http = inject(HttpClient);

  private get<T>(path: string, query: Record<string, string | number | null | undefined> = {}) {
    return firstValueFrom(this.http.get<T>(`${BASE}${path}`, { params: params(query) }));
  }

  private post<T>(path: string, body: unknown = {}) {
    return firstValueFrom(this.http.post<T>(`${BASE}${path}`, body));
  }

  private put<T>(path: string, body: unknown) {
    return firstValueFrom(this.http.put<T>(`${BASE}${path}`, body));
  }

  overview(): Promise<AdminOverview> {
    return this.get('/overview');
  }

  aiStatus(): Promise<AiStatus> {
    return this.get('/ai/status');
  }

  articles(
    status: ArticleStatus | null,
    cursor: string | null,
  ): Promise<Page<AdminArticleListItem>> {
    return this.get('/articles', { status, cursor, limit: 30 });
  }

  article(id: string): Promise<AdminArticleDetail> {
    return this.get(`/articles/${id}`);
  }

  decide(id: string, decision: ReviewDecision, notes: string | null): Promise<AdminArticleDetail> {
    return this.post(`/articles/${id}/review`, { decision, notes });
  }

  edit(id: string, body: EditArticle): Promise<AdminArticleDetail> {
    return this.put(`/articles/${id}`, body);
  }

  verifyClaim(id: string, claimId: string, body: VerifyClaim): Promise<AdminArticleDetail> {
    return this.post(`/articles/${id}/claims/${claimId}/verify`, body);
  }

  editions(cursor: string | null): Promise<Page<AdminEditionListItem>> {
    return this.get('/editions', { cursor, limit: 20 });
  }

  edition(date: string): Promise<AdminEditionDetail> {
    return this.get(`/editions/${date}`);
  }

  prepare(date: string): Promise<{ result: PreparationResult; detail: AdminEditionDetail }> {
    return this.post(`/editions/${date}/prepare`);
  }

  compose(
    date: string,
    pieces: { articleId: string; slot: EditionSlot }[],
    editorNote: string | null,
  ): Promise<AdminEditionDetail> {
    return this.put(`/editions/${date}/articles`, { pieces, editorNote });
  }

  publish(
    date: string,
    confirmReduced: boolean,
  ): Promise<{ published: boolean; alreadyPublished: boolean; detail: AdminEditionDetail }> {
    return this.post(`/editions/${date}/publish`, { confirmReduced });
  }

  settings(): Promise<AdminSettings> {
    return this.get('/settings');
  }

  saveSettings(values: EditorialSettingsValues, version: number): Promise<AdminSettings> {
    return this.put('/settings', { values, version });
  }

  users(query: string, cursor: string | null): Promise<Page<AdminUser>> {
    return this.get('/users', { query, cursor, limit: 30 });
  }

  setRole(id: string, role: Role): Promise<AdminUser> {
    return this.put(`/users/${id}/role`, { role });
  }

  block(id: string, reason: string): Promise<AdminUser> {
    return this.post(`/users/${id}/block`, { reason });
  }

  /** Quita la verificación en dos pasos (dispositivo perdido) y cierra todas sus sesiones. */
  resetMfa(id: string): Promise<AdminUser> {
    return this.post(`/users/${id}/mfa/reset`);
  }

  unblock(id: string): Promise<AdminUser> {
    return this.post(`/users/${id}/unblock`);
  }

  /** Encola un disparo manual; la clave de idempotencia evita repetirlo si se reintenta la petición. */
  triggerJob(jobKey: string, idempotencyKey: string): Promise<TriggerResult> {
    return firstValueFrom(
      this.http.post<TriggerResult>(`${BASE}/jobs/${encodeURIComponent(jobKey)}/trigger`, null, {
        headers: { 'Idempotency-Key': idempotencyKey },
      }),
    );
  }

  runs(job: string | null, cursor: string | null): Promise<Page<JobRun>> {
    return this.get('/runs', { job, cursor, limit: 30 });
  }

  auditLogs(entityType: string | null, cursor: string | null): Promise<Page<AuditEntry>> {
    return this.get('/audit-logs', { entityType, cursor, limit: 50 });
  }

  sources(): Promise<AdminSourceEntry[]> {
    return this.get('/sources');
  }
}
