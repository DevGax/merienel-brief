/** Tipos de la API de administración (docs/API.md, Administración). Los enums viajan en camelCase. */

export type ArticleStatus =
  | 'discovered'
  | 'processing'
  | 'pendingReview'
  | 'approved'
  | 'published'
  | 'rejected'
  | 'archived';
export type ArticleKind = 'news' | 'explainer' | 'brief';
export type ReviewDecision = 'approve' | 'reject' | 'returnToReview' | 'archive';
export type ClaimSupport = 'pending' | 'supported' | 'partial' | 'unsupported' | 'contradicted';
export type EditionStatus = 'draft' | 'ready' | 'published' | 'archived';
export type EditionKind = 'full' | 'reduced' | 'fallback';
export type EditionSlot = 'lead' | 'news' | 'explainer' | 'brief';
export type Role = 'Reader' | 'Editor' | 'Admin';

export interface Page<T> {
  items: T[];
  nextCursor: string | null;
}

export interface AdminArticleListItem {
  id: string;
  slug: string;
  headline: string;
  kind: ArticleKind;
  status: ArticleStatus;
  category: string;
  qualityScore: number | null;
  isSensitive: boolean;
  readingTimeSeconds: number;
  keyClaims: number;
  unbackedKeyClaims: number;
  origin: string;
  updatedAt: string;
}

export interface AdminSource {
  id: string;
  position: number;
  role: 'primary' | 'corroborating' | 'background';
  publisher: string;
  citedTitle: string;
  citedUrl: string;
  sourceItemId: string | null;
  excerpt: string | null;
  allowsExcerpt: boolean;
}

export interface AdminClaim {
  id: string;
  position: number;
  text: string;
  importance: 'key' | 'supporting';
  support: ClaimSupport;
  isBacked: boolean;
  evidence: { sourceItemId: string; quote: string | null; locator: string }[];
}

export interface AdminEvaluation {
  evaluator: string;
  overallScore: number;
  decision: string;
  reasons: string[];
  scores: Record<string, unknown>;
  promptVersion: string;
  createdAt: string;
}

export interface AdminReview {
  action: string;
  fromStatus: ArticleStatus;
  toStatus: ArticleStatus;
  reviewerId: string | null;
  notes: string;
  createdAt: string;
}

export interface AdminArticleDetail {
  id: string;
  slug: string;
  kind: ArticleKind;
  status: ArticleStatus;
  categoryId: string;
  category: string;
  headline: string;
  subheadline: string;
  summary: string;
  bodyMarkdown: string;
  context: string;
  keyFacts: string[];
  readingTimeSeconds: number;
  qualityScore: number | null;
  isSensitive: boolean;
  promptVersion: string;
  origin: string;
  sources: AdminSource[];
  claims: AdminClaim[];
  questions: { prompt: string; options: string[]; correctOption: number; explanation: string }[];
  evaluations: AdminEvaluation[];
  reviews: AdminReview[];
  blockers: string[];
  allowedDecisions: ReviewDecision[];
  canEdit: boolean;
}

export interface EditArticle {
  headline: string;
  subheadline: string;
  summary: string;
  bodyMarkdown: string;
  context: string | null;
  keyFacts: string[];
  notes: string | null;
}

export interface VerifyClaim {
  support: ClaimSupport;
  sourceItemId: string | null;
  quote: string | null;
  notes: string;
}

export interface AdminEditionListItem {
  id: string;
  editionDate: string;
  number: number;
  status: EditionStatus;
  kind: EditionKind;
  title: string;
  pieces: number;
  totalSeconds: number;
  publishedAt: string | null;
}

export interface AdminEditionPiece {
  articleId: string;
  position: number;
  slot: EditionSlot;
  headline: string;
  kind: ArticleKind;
  category: string;
  readingTimeSeconds: number;
  status: ArticleStatus;
}

export interface AdminEditionCandidate {
  articleId: string;
  headline: string;
  kind: ArticleKind;
  category: string;
  readingTimeSeconds: number;
  qualityScore: number | null;
}

export interface CompositionRules {
  minPieces: number;
  minReducedPieces: number;
  maxPieces: number;
  maxPerCategory: number;
  maxNews: number;
  maxBriefs: number;
  maxTotalSeconds: number;
  newsMaxAgeHours: number;
}

export interface SelectionEntry {
  articleId: string;
  headline: string;
  slot?: EditionSlot;
  reason?: string;
}

export interface SelectionRationale {
  automatic: boolean;
  composedAt?: string;
  selected?: SelectionEntry[];
  excluded?: SelectionEntry[];
  expired?: SelectionEntry[];
}

export interface AdminEditionDetail {
  editionDate: string;
  edition: AdminEditionListItem | null;
  editorNote: string | null;
  pieces: AdminEditionPiece[];
  rationale: SelectionRationale | null;
  available: AdminEditionCandidate[];
  canPrepare: boolean;
  canPublish: boolean;
  rules: CompositionRules;
}

export interface PreparationResult {
  editionDate: string;
  editionId: string | null;
  kind: EditionKind | null;
  pieces: number;
  totalSeconds: number;
  expired: number;
  changed: boolean;
  message: string;
}

export interface QualitySettings {
  approveThreshold: number;
  rejectThreshold: number;
  autoApprove: boolean;
}

export interface BudgetSettings {
  dailyUsd: number;
  monthlyUsd: number;
  maxArticlesPerDay: number;
}

export interface GenerationSettings {
  newsPerRun: number;
  ephemeridesPerRun: number;
  evergreenPerRun: number;
  minRelevance: number;
}

/** Política de lectura del archivo (ADR-005, ADR-030). */
export interface ArchiveSettings {
  readingPolicy: 'sharedDailyBudget' | 'unlimited';
}

export interface TriggerResult {
  jobKey: string;
  requestId: string;
  accepted: boolean;
}

export interface EditorialSettingsValues {
  composition: CompositionRules;
  quality: QualitySettings;
  budget: BudgetSettings;
  generation: GenerationSettings;
  archive: ArchiveSettings;
}

export interface AdminSettings {
  values: EditorialSettingsValues;
  defaults: EditorialSettingsValues;
  version: number;
  updatedAt: string | null;
  updatedBy: string | null;
}

export interface AiStatus {
  spentTodayUsd: number;
  dailyBudgetUsd: number;
  spentMonthUsd: number;
  monthlyBudgetUsd: number;
  callsToday: number;
  failuresToday: number;
  budgetRefusalsToday: number;
  lastCallAt: string | null;
  lastOutcome: string | null;
  todayByOperation: { operation: string; calls: number; failures: number; costUsd: number }[];
  recentErrors: {
    at: string;
    operation: string;
    outcome: string;
    errorCode: string;
    model: string;
  }[];
}

export interface EditionSummary {
  editionDate: string;
  number: number;
  status: EditionStatus;
  kind: EditionKind;
  pieces: number;
}

export interface AdminOverview {
  today: string;
  current: EditionSummary | null;
  todayEdition: EditionSummary | null;
  tomorrow: EditionSummary | null;
  articlesByStatus: Partial<Record<ArticleStatus, number>>;
  educationalReserve: number;
  reserveTarget: number;
  ai: AiStatus;
  alerts: string[];
}

export interface AdminUser {
  id: string;
  email: string;
  displayName: string | null;
  role: Role;
  emailConfirmed: boolean;
  blocked: boolean;
  blockedReason: string | null;
  createdAt: string;
  lastLoginAt: string | null;
  /** Tiene activada la verificación en dos pasos. */
  mfaEnabled: boolean;
}

export interface JobRun {
  id: string;
  kind: string;
  trigger: string;
  triggeredBy: string | null;
  idempotencyKey: string;
  status: string;
  startedAt: string;
  finishedAt: string | null;
  itemsIn: number;
  itemsOut: number;
  errorSummary: string;
  details: string | null;
}

export interface AuditEntry {
  id: number;
  occurredAt: string;
  actorId: string | null;
  actorRole: string;
  action: string;
  entityType: string;
  entityId: string;
  before: string | null;
  after: string | null;
  ip: string | null;
  correlationId: string | null;
}

export interface AdminSourceEntry {
  id: string;
  name: string;
  connector: string;
  homepageUrl: string;
  licenseType: string;
  licenseVerifiedAt: string | null;
  usageMode: string;
  isEnabled: boolean;
  disabledReason: string;
  lastSucceededAt: string | null;
  consecutiveFailures: number;
  lastError: string;
}

export const STATUS_LABELS: Record<ArticleStatus, string> = {
  discovered: 'Descubierto',
  processing: 'En proceso',
  pendingReview: 'En revisión',
  approved: 'Aprobado',
  published: 'Publicado',
  rejected: 'Rechazado',
  archived: 'Archivado',
};

export const KIND_LABELS: Record<ArticleKind, string> = {
  news: 'Actualidad',
  explainer: 'Explicativo',
  brief: 'Dato breve',
};

export const SLOT_LABELS: Record<EditionSlot, string> = {
  lead: 'Principal',
  news: 'Actualidad',
  explainer: 'Explicativo',
  brief: 'Dato breve',
};

export const EDITION_STATUS_LABELS: Record<EditionStatus, string> = {
  draft: 'Borrador',
  ready: 'Lista',
  published: 'Publicada',
  archived: 'Archivada',
};

export const EDITION_KIND_LABELS: Record<EditionKind, string> = {
  full: 'Completa',
  reduced: 'Reducida',
  fallback: 'Respaldo',
};

export const DECISION_LABELS: Record<ReviewDecision, string> = {
  approve: 'Aprobar',
  reject: 'Rechazar',
  returnToReview: 'Devolver a revisión',
  archive: 'Archivar',
};

export const SUPPORT_LABELS: Record<ClaimSupport, string> = {
  pending: 'Pendiente',
  supported: 'Respaldada',
  partial: 'Parcial',
  unsupported: 'Sin respaldo',
  contradicted: 'Contradicha',
};

/** «4 min 30 s» a partir de segundos. */
export function duration(seconds: number): string {
  const m = Math.floor(seconds / 60);
  const s = seconds % 60;
  return m === 0 ? `${s} s` : s === 0 ? `${m} min` : `${m} min ${s} s`;
}

const DATE_TIME = new Intl.DateTimeFormat('es-ES', {
  dateStyle: 'short',
  timeStyle: 'short',
  timeZone: 'Europe/Madrid',
});
const LONG_DATE = new Intl.DateTimeFormat('es-ES', {
  weekday: 'long',
  day: 'numeric',
  month: 'long',
  timeZone: 'UTC',
});

export function dateTime(iso: string | null): string {
  return iso ? DATE_TIME.format(new Date(iso)) : '—';
}

/** «martes, 16 de diciembre» a partir de «2026-12-16». */
export function longDate(isoDate: string): string {
  return LONG_DATE.format(new Date(`${isoDate}T00:00:00Z`));
}

export function usd(value: number): string {
  return new Intl.NumberFormat('es-ES', { style: 'currency', currency: 'USD' }).format(value);
}

/** Suma días a una fecha «yyyy-MM-dd». */
export function addDays(isoDate: string, days: number): string {
  const date = new Date(`${isoDate}T00:00:00Z`);
  date.setUTCDate(date.getUTCDate() + days);
  return date.toISOString().slice(0, 10);
}
