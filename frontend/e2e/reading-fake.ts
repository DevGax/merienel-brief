// API de lectura simulada con estado, compartida por todas las pestañas del contexto. No reproduce
// las reglas de abono del servidor (las cubren las pruebas de integración): cobra un tramo fijo por
// latido de la sesión activa y registra lo que envía el cliente, que es lo que aquí se verifica.
import { BrowserContext, Route } from '@playwright/test';

import { CATEGORIES } from './support';

export const USER = {
  id: 'u-1',
  email: 'lectora@example.com',
  displayName: 'Lectora',
  roles: ['Reader'],
};

const category = (index: number) => {
  const c = CATEGORIES[index];
  return { id: c.id, slug: c.slug, name: c.name, accentToken: c.accentToken };
};

const card = (n: number, slot: string, cat: number) => ({
  id: `a-${n}`,
  slug: `pieza-${n}`,
  kind: slot === 'brief' ? 'brief' : 'news',
  slot,
  position: n,
  headline: `Titular de la pieza ${n}`,
  subheadline: `Subtítulo de la pieza ${n}`,
  summary: `Resumen breve de la pieza ${n}, con lo esencial en dos líneas.`,
  readingTimeSeconds: 120,
  category: category(cat),
  read: false,
  saved: false,
});

export const CARDS = [
  card(1, 'lead', 0),
  card(2, 'news', 1),
  card(3, 'news', 0),
  card(4, 'brief', 2),
];

/** Edición de ayer, ya en el archivo. */
export const ARCHIVE_DATE = '2026-12-14';
export const ARCHIVE_CARDS = [
  { ...card(11, 'lead', 1), headline: 'El acueducto de Segovia sigue en pie' },
  { ...card(12, 'news', 0), headline: 'La energía de fusión en diez preguntas' },
  { ...card(13, 'brief', 2), headline: 'Un dato del archivo' },
];

const plain = (text: string) =>
  text
    .normalize('NFD')
    .replace(/\p{Mn}/gu, '')
    .toLowerCase();

export interface Beat {
  sessionId: string;
  sequence: number;
  takeOver: boolean;
}

export class ReadingFake {
  remaining = 600;
  active: string | null = null;
  readonly opened: string[] = [];
  readonly beats: Beat[] = [];
  readonly pauses: string[] = [];
  /** Segundos cobrados por latido de la sesión activa. */
  creditPerBeat = 15;
  /** Política del archivo (ADR-030). */
  archivePolicy: 'sharedDailyBudget' | 'unlimited' = 'sharedDailyBudget';
  /** Ediciones antiguas de relleno para paginar el archivo. */
  extraArchivePages = 0;
  readonly saved = new Map<string, string>();
  readonly answers = new Map<string, number>();
  readonly searches: string[] = [];
  private counter = 0;

  private status(sessionId: string | null) {
    const state =
      this.remaining === 0
        ? 'exhausted'
        : sessionId !== null && this.active === sessionId
          ? 'active'
          : this.active !== null
            ? 'activeElsewhere'
            : 'available';
    return {
      remainingSeconds: this.remaining,
      consumedSeconds: 600 - this.remaining,
      state,
      usageDate: '2026-12-15',
      resetsAt: '2026-12-15T23:00:00Z',
      serverTime: '2026-12-15T10:00:00Z',
    };
  }

  private exhausted(route: Route) {
    return route.fulfill({
      status: 403,
      contentType: 'application/problem+json',
      body: JSON.stringify({
        type: 'https://merienel-brief/problems/daily-limit-reached',
        title: 'Has completado tus diez minutos de hoy',
        status: 403,
        code: 'daily-limit-reached',
      }),
    });
  }

  article(slug: string) {
    const archived = ARCHIVE_CARDS.some((c) => c.slug === slug);
    const cards = archived ? ARCHIVE_CARDS : CARDS;
    const index = cards.findIndex((c) => c.slug === slug);
    const c = cards[index];
    if (!c) return null;
    const question = `q-${c.id}`;
    const chosen = this.answers.get(question);
    return {
      ...c,
      saved: this.saved.has(c.id),
      editionId: archived ? 'e-0' : 'e-1',
      editionDate: archived ? ARCHIVE_DATE : '2026-12-15',
      metered: !archived || this.archivePolicy === 'sharedDailyBudget',
      bodyMarkdown: `Primer párrafo con **un dato** y *un matiz*.\n\nSegundo párrafo de ${c.headline}.`,
      context: 'Contexto para entender la pieza.',
      keyFacts: ['Un dato clave.', 'Otro dato clave.'],
      publishedAt: '2026-12-15T06:00:00Z',
      sections: [{ position: 0, heading: 'Una sección', bodyMarkdown: 'Texto de la sección.' }],
      sources: [
        {
          position: 0,
          role: 'primary',
          publisher: 'Museo Británico',
          title: 'Ficha del objeto',
          url: 'https://www.britishmuseum.org/',
          accessedAt: '2026-12-14T10:00:00Z',
        },
      ],
      questions: [
        {
          id: question,
          position: 0,
          prompt: '¿Qué afirma la pieza?',
          options: ['Una cosa', 'Otra cosa', 'Ninguna'],
          answer: chosen === undefined ? null : this.result(chosen),
        },
      ],
      next: cards[index + 1] ?? null,
    };
  }

  private result(selectedOption: number) {
    return {
      selectedOption,
      isCorrect: selectedOption === 1,
      correctOption: 1,
      explanation: 'La pieza lo explica en su segundo párrafo.',
    };
  }

  private libraryItem(id: string, at: string) {
    const archived = ARCHIVE_CARDS.find((c) => c.id === id);
    const c = archived ?? CARDS.find((x) => x.id === id)!;
    return {
      articleId: c.id,
      slug: c.slug,
      headline: c.headline,
      summary: c.summary,
      category: c.category,
      readingTimeSeconds: c.readingTimeSeconds,
      at,
      readSeconds: null,
      completed: null,
      inCurrentEdition: !archived,
      editionDate: archived ? ARCHIVE_DATE : '2026-12-15',
    };
  }

  private archive(route: Route) {
    const url = new URL(route.request().url());
    const parts = url.pathname.split('/').filter(Boolean); // api v1 archive …
    const notFound = (code: string) =>
      route.fulfill({
        status: 404,
        contentType: 'application/problem+json',
        body: JSON.stringify({ status: 404, code, title: 'No está en el archivo' }),
      });
    if (parts[3] === 'editions' && parts.length === 4) {
      const cursor = url.searchParams.get('cursor');
      const extra = Array.from({ length: this.extraArchivePages }, (_, i) => {
        const date = `2026-11-${String(28 - i).padStart(2, '0')}`;
        return {
          id: `e-old-${i}`,
          editionDate: date,
          number: 9 - i,
          kind: 'full',
          title: `Edición antigua ${i + 1}`,
          pieces: 4,
          leadHeadline: null,
          leadCategory: null,
        };
      });
      const first = {
        id: 'e-0',
        editionDate: ARCHIVE_DATE,
        number: 11,
        kind: 'full',
        title: 'Lo que pasó ayer',
        pieces: ARCHIVE_CARDS.length,
        leadHeadline: ARCHIVE_CARDS[0].headline,
        leadCategory: ARCHIVE_CARDS[0].category,
      };
      const items = cursor ? extra : [first];
      return route.fulfill({
        json: {
          items,
          nextCursor: !cursor && extra.length ? ARCHIVE_DATE : null,
          readingPolicy: this.archivePolicy,
        },
      });
    }
    if (parts[3] === 'editions') {
      if (parts[4] !== ARCHIVE_DATE) return notFound('edition-not-in-archive');
      return route.fulfill({
        json: {
          id: 'e-0',
          editionDate: ARCHIVE_DATE,
          number: 11,
          kind: 'full',
          title: 'Lo que pasó ayer',
          editorNote: '',
          publishedAt: `${ARCHIVE_DATE}T06:00:00Z`,
          readingPolicy: this.archivePolicy,
          articles: ARCHIVE_CARDS.map((c) => ({ ...c, saved: this.saved.has(c.id) })),
        },
      });
    }
    const article = ARCHIVE_CARDS.some((c) => c.slug === parts[4]) ? this.article(parts[4]) : null;
    if (!article) return notFound('article-not-in-archive');
    if (article.metered && this.remaining === 0) return this.exhausted(route);
    return route.fulfill({ json: article });
  }

  private search(route: Route) {
    const url = new URL(route.request().url());
    const q = url.searchParams.get('q') ?? '';
    const category = url.searchParams.get('category');
    this.searches.push(q);
    const words = plain(q)
      .split(/\s+/)
      .filter((w) => w.length > 2);
    const results = [...CARDS, ...ARCHIVE_CARDS]
      .filter((c) => !category || c.category.slug === category)
      .filter((c) => words.length > 0 && words.every((w) => plain(c.headline).includes(w)))
      .map((c) => {
        const archived = ARCHIVE_CARDS.includes(c);
        return {
          articleId: c.id,
          slug: c.slug,
          headline: c.headline,
          summary: c.summary,
          category: c.category,
          readingTimeSeconds: c.readingTimeSeconds,
          editionDate: archived ? ARCHIVE_DATE : '2026-12-15',
          inCurrentEdition: !archived,
        };
      });
    return route.fulfill({ json: { query: q, results } });
  }

  async install(context: BrowserContext) {
    await context.route('**/api/v1/categories', (r) => r.fulfill({ json: CATEGORIES }));
    await context.route('**/api/v1/auth/refresh', (r) =>
      r.fulfill({
        json: {
          accessToken: 'token-de-prueba',
          accessTokenExpiresAt: '2099-01-01T00:00:00Z',
          user: USER,
        },
      }),
    );
    await context.route('**/api/v1/reading/status', (r) => r.fulfill({ json: this.status(null) }));
    await context.route('**/api/v1/editions/current', (r) =>
      r.fulfill({
        json: {
          id: 'e-1',
          editionDate: '2026-12-15',
          number: 12,
          kind: 'full',
          title: 'Lo que cabe en diez minutos',
          editorNote: '',
          publishedAt: '2026-12-15T06:00:00Z',
          articles: CARDS,
        },
      }),
    );
    await context.route('**/api/v1/editions/current/articles/*', (r) => {
      if (this.remaining === 0) return this.exhausted(r);
      const slug = new URL(r.request().url()).pathname.split('/').pop()!;
      return r.fulfill({ json: this.article(slug) });
    });
    await context.route(/\/api\/v1\/archive\//, (r) => this.archive(r));
    await context.route(/\/api\/v1\/search(\?|$)/, (r) => this.search(r));
    await context.route('**/api/v1/articles/*/questions/*/answer', (r) => {
      const question = r.request().url().split('/').at(-2)!;
      const body = r.request().postDataJSON() as { selectedOption: number };
      if (!this.answers.has(question)) this.answers.set(question, body.selectedOption);
      return r.fulfill({ json: this.result(this.answers.get(question)!) });
    });
    await context.route('**/api/v1/reading-sessions', (r) => {
      if (this.remaining === 0) return this.exhausted(r);
      const id = `s-${++this.counter}`;
      this.opened.push(id);
      if (this.active === null) this.active = id;
      return r.fulfill({
        status: 201,
        json: {
          sessionId: id,
          heartbeatIntervalSeconds: 15,
          inactivityThresholdSeconds: 60,
          status: this.status(id),
        },
      });
    });
    await context.route('**/api/v1/reading-sessions/*/heartbeats', (r) => {
      const sessionId = r.request().url().split('/').at(-2)!;
      const body = r.request().postDataJSON() as { sequence: number; takeOver: boolean };
      this.beats.push({ sessionId, sequence: body.sequence, takeOver: body.takeOver });
      if (this.remaining > 0 && (body.takeOver || this.active === null)) this.active = sessionId;
      if (this.remaining > 0 && this.active === sessionId) {
        this.remaining = Math.max(0, this.remaining - this.creditPerBeat);
        if (this.remaining === 0) this.active = null;
      }
      return r.fulfill({ json: this.status(sessionId) });
    });
    await context.route('**/api/v1/reading-sessions/*/pause', (r) => {
      const sessionId = r.request().url().split('/').at(-2)!;
      this.pauses.push(sessionId);
      if (this.active === sessionId) this.active = null;
      return r.fulfill({ json: this.status(sessionId) });
    });
    await context.route('**/api/v1/reading/closing-summary', (r) =>
      r.fulfill({
        json: {
          status: this.status(null),
          articles: [
            {
              id: 'a-1',
              slug: 'pieza-1',
              headline: 'Titular de la pieza 1',
              categoryName: CATEGORIES[0].name,
              categoryAccentToken: CATEGORIES[0].accentToken,
              readSeconds: 600,
              completed: true,
            },
          ],
          learned: [{ fact: 'Un dato clave.', articleHeadline: 'Titular de la pieza 1' }],
          answers: [],
        },
      }),
    );
    await context.route('**/api/v1/me/history', (r) => r.fulfill({ json: [] }));
    await context.route('**/api/v1/me/saved', (r) =>
      r.fulfill({ json: [...this.saved].reverse().map(([id, at]) => this.libraryItem(id, at)) }),
    );
    await context.route('**/api/v1/me/saved/*', (r) => {
      const id = r.request().url().split('/').pop()!;
      if (r.request().method() === 'PUT') this.saved.set(id, '2026-12-15T10:05:00Z');
      else this.saved.delete(id);
      return r.fulfill({ status: 204 });
    });
  }

  beatsOf(sessionId: string): Beat[] {
    return this.beats.filter((b) => b.sessionId === sessionId);
  }
}
