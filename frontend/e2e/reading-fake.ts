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
    const index = CARDS.findIndex((c) => c.slug === slug);
    const c = CARDS[index];
    return {
      ...c,
      editionId: 'e-1',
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
          id: `q-${c.id}`,
          position: 0,
          prompt: '¿Qué afirma la pieza?',
          options: ['Una cosa', 'Otra cosa', 'Ninguna'],
          answer: null,
        },
      ],
      next: CARDS[index + 1] ?? null,
    };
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
    await context.route('**/api/v1/me/saved', (r) => r.fulfill({ json: [] }));
  }

  beatsOf(sessionId: string): Beat[] {
    return this.beats.filter((b) => b.sessionId === sessionId);
  }
}
