/** Contratos de lectura (docs/API.md, «Edición y lectura»). Los enums llegan en camelCase. */

export type ReadingState = 'available' | 'active' | 'activeElsewhere' | 'exhausted';
export type ArticleKind = 'news' | 'explainer' | 'brief';
export type EditionSlot = 'lead' | 'news' | 'explainer' | 'brief';

export interface CategoryRef {
  id: string;
  slug: string;
  name: string;
  accentToken: string;
}

export interface ArticleCard {
  id: string;
  slug: string;
  kind: ArticleKind;
  slot: EditionSlot;
  position: number;
  headline: string;
  subheadline: string;
  summary: string;
  readingTimeSeconds: number;
  category: CategoryRef;
  read: boolean;
  saved: boolean;
}

export interface Edition {
  id: string;
  editionDate: string;
  number: number;
  kind: string;
  title: string;
  editorNote: string;
  publishedAt: string;
  articles: ArticleCard[];
}

export interface AnswerResult {
  selectedOption: number;
  isCorrect: boolean;
  correctOption: number;
  explanation: string;
}

export interface Question {
  id: string;
  position: number;
  prompt: string;
  options: string[];
  answer: AnswerResult | null;
}

export interface Source {
  position: number;
  role: 'primary' | 'corroborating' | 'background';
  publisher: string;
  title: string;
  url: string;
  accessedAt: string;
}

export interface Article {
  id: string;
  editionId: string;
  /** Fecha de la edición a la que pertenece (YYYY-MM-DD). */
  editionDate: string;
  /** Si leerlo descuenta tiempo: la edición del día siempre; el archivo según su política. */
  metered: boolean;
  slug: string;
  kind: ArticleKind;
  headline: string;
  subheadline: string;
  summary: string;
  bodyMarkdown: string;
  context: string;
  keyFacts: string[];
  readingTimeSeconds: number;
  publishedAt: string;
  category: CategoryRef;
  sections: { position: number; heading: string; bodyMarkdown: string }[];
  sources: Source[];
  questions: Question[];
  saved: boolean;
  next: ArticleCard | null;
}

export interface ReadingStatus {
  remainingSeconds: number;
  consumedSeconds: number;
  state: ReadingState;
  usageDate: string;
  resetsAt: string;
  serverTime: string;
}

export interface OpenedSession {
  sessionId: string;
  heartbeatIntervalSeconds: number;
  inactivityThresholdSeconds: number;
  status: ReadingStatus;
}

export interface ClosingSummary {
  status: ReadingStatus;
  articles: {
    id: string;
    slug: string;
    headline: string;
    categoryName: string;
    categoryAccentToken: string;
    readSeconds: number;
    completed: boolean;
  }[];
  learned: { fact: string; articleHeadline: string }[];
  answers: {
    prompt: string;
    selectedOption: string;
    correctOption: string;
    isCorrect: boolean;
    explanation: string;
  }[];
}

export interface LibraryItem {
  articleId: string;
  slug: string;
  headline: string;
  summary: string;
  category: CategoryRef;
  readingTimeSeconds: number;
  at: string;
  readSeconds: number | null;
  completed: boolean | null;
  inCurrentEdition: boolean;
  /** Fecha de su edición publicada (actual o archivada); null si ya no está en ninguna. */
  editionDate: string | null;
}

/** Política de lectura del archivo (ADR-005, ADR-030). */
export type ArchiveReadingPolicy = 'sharedDailyBudget' | 'unlimited';

export interface ArchiveEditionItem {
  id: string;
  editionDate: string;
  number: number;
  kind: string;
  title: string;
  pieces: number;
  leadHeadline: string | null;
  leadCategory: CategoryRef | null;
}

export interface ArchiveEditionPage {
  items: ArchiveEditionItem[];
  nextCursor: string | null;
  readingPolicy: ArchiveReadingPolicy;
}

export interface ArchiveEdition {
  id: string;
  editionDate: string;
  number: number;
  kind: string;
  title: string;
  editorNote: string;
  publishedAt: string;
  readingPolicy: ArchiveReadingPolicy;
  articles: ArticleCard[];
}

export interface SearchResult {
  articleId: string;
  slug: string;
  headline: string;
  summary: string;
  category: CategoryRef;
  readingTimeSeconds: number;
  editionDate: string;
  inCurrentEdition: boolean;
}

export interface SearchResponse {
  query: string;
  results: SearchResult[];
}

/** Enlace de lectura de una pieza: la edición de hoy o su edición del archivo. */
export function articleLink(item: {
  slug: string;
  inCurrentEdition: boolean;
  editionDate: string | null;
}): string | null {
  if (item.inCurrentEdition) return `/hoy/${item.slug}`;
  return item.editionDate ? `/archivo/${item.editionDate}/${item.slug}` : null;
}

/** «17 de diciembre de 2026» a partir de una fecha YYYY-MM-DD (sin desplazamiento de zona). */
export function longDate(isoDate: string): string {
  const [y, m, d] = isoDate.split('-').map(Number);
  return new Intl.DateTimeFormat('es-ES', {
    day: 'numeric',
    month: 'long',
    year: 'numeric',
    timeZone: 'UTC',
  }).format(new Date(Date.UTC(y, m - 1, d)));
}

/** Minutos de lectura redondeados hacia arriba (mínimo 1). */
export function readingMinutes(seconds: number): number {
  return Math.max(1, Math.ceil(seconds / 60));
}
