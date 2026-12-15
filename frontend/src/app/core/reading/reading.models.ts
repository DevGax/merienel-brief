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
}

/** Minutos de lectura redondeados hacia arriba (mínimo 1). */
export function readingMinutes(seconds: number): number {
  return Math.max(1, Math.ceil(seconds / 60));
}
