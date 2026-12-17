// API de la mesa de redacción simulada con estado: lo justo para recorrer revisión → aprobación →
// preparación → publicación desde la interfaz. Las reglas reales (puertas, concurrencia, auditoría)
// las cubren las pruebas de integración contra PostgreSQL.
import { BrowserContext, Route } from '@playwright/test';

import { CATEGORIES } from './support';

export const TODAY = '2026-12-16';

type Status = 'pendingReview' | 'approved' | 'published' | 'rejected' | 'archived';

interface FakeArticle {
  id: string;
  headline: string;
  status: Status;
  backed: boolean;
  category: string;
}

function problem(route: Route, status: number, code: string, detail: string) {
  return route.fulfill({
    status,
    contentType: 'application/problem+json',
    body: JSON.stringify({
      type: `https://merienel-brief/problems/${code}`,
      title: 'Regla de negocio incumplida',
      status,
      detail,
    }),
  });
}

export class AdminFake {
  readonly decisions: { id: string; decision: string; notes: string | null }[] = [];
  articles: FakeArticle[] = [
    {
      id: 'a-1',
      headline: 'El acueducto que no necesita argamasa',
      status: 'pendingReview',
      backed: true,
      category: CATEGORIES[0].name,
    },
    {
      id: 'a-2',
      headline: 'Cómo se mide un terremoto',
      status: 'pendingReview',
      backed: false,
      category: CATEGORIES[1].name,
    },
    {
      id: 'a-3',
      headline: 'El primer mapa del cielo',
      status: 'approved',
      backed: true,
      category: CATEGORIES[2].name,
    },
  ];
  edition: { status: 'ready' | 'published'; kind: 'full' | 'reduced'; pieces: string[] } | null =
    null;
  settingsVersion = 0;
  readonly triggered: string[] = [];
  readonly runs: {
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
  }[] = [];
  /** Simula que otro Admin guardó entre medias. */
  settingsConflict = false;

  /** `mfa`: la sesión superó la verificación en dos pasos, que la mesa exige (ADR-035). */
  constructor(
    private readonly roles: string[] = ['Reader', 'Editor'],
    private readonly mfa = true,
  ) {}

  private detail(a: FakeArticle) {
    const blockers = a.backed ? [] : ['Afirmaciones clave sin respaldo: C1.'];
    return {
      id: a.id,
      slug: a.id,
      kind: 'explainer',
      status: a.status,
      categoryId: 'c',
      category: a.category,
      headline: a.headline,
      subheadline: 'Subtítulo de la pieza',
      summary: 'Resumen de la pieza.',
      bodyMarkdown: 'Primer párrafo del cuerpo.\n\nSegundo párrafo.',
      context: '',
      keyFacts: ['Dato clave verificado.'],
      readingTimeSeconds: 120,
      qualityScore: 0.82,
      isSensitive: false,
      promptVersion: 'draft-v3',
      origin: 'topic',
      sources: [
        {
          id: 's-1',
          position: 1,
          role: 'primary',
          publisher: 'Fuente de prueba',
          citedTitle: 'Documento de referencia',
          citedUrl: 'https://fuente.test/doc',
          sourceItemId: 'i-1',
          excerpt: 'El acueducto conserva 167 arcos.',
          allowsExcerpt: true,
        },
      ],
      claims: [
        {
          id: 'c-1',
          position: 1,
          text: 'El acueducto conserva 167 arcos.',
          importance: 'key',
          support: a.backed ? 'supported' : 'pending',
          isBacked: a.backed,
          evidence: a.backed
            ? [{ sourceItemId: 'i-1', quote: '167 arcos', locator: 'párrafo 1' }]
            : [],
        },
      ],
      questions: [],
      evaluations: [
        {
          evaluator: 'model',
          overallScore: 0.82,
          decision: 'review',
          reasons: ['Buena estructura.'],
          scores: {},
          promptVersion: 'eval-v2',
          createdAt: '2026-12-16T08:00:00Z',
        },
      ],
      reviews: [],
      blockers,
      allowedDecisions:
        a.status === 'pendingReview'
          ? ['approve', 'reject']
          : a.status === 'approved'
            ? ['returnToReview', 'archive']
            : a.status === 'rejected'
              ? ['archive']
              : [],
      canEdit: a.status === 'pendingReview' || a.status === 'approved',
    };
  }

  private editionDetail(date: string) {
    const isToday = date === TODAY;
    const e = isToday ? this.edition : null;
    const pieces = (e?.pieces ?? []).map((id, i) => {
      const a = this.articles.find((x) => x.id === id)!;
      return {
        articleId: id,
        position: i + 1,
        slot: i === 0 ? 'lead' : 'explainer',
        headline: a.headline,
        kind: 'explainer',
        category: a.category,
        readingTimeSeconds: 120,
        status: a.status,
      };
    });
    const available = this.articles
      .filter((a) => a.status === 'approved' && !(e?.pieces ?? []).includes(a.id))
      .map((a) => ({
        articleId: a.id,
        headline: a.headline,
        kind: 'explainer',
        category: a.category,
        readingTimeSeconds: 120,
        qualityScore: 0.8,
      }));
    return {
      editionDate: date,
      edition: e
        ? {
            id: 'e-1',
            editionDate: date,
            number: 12,
            status: e.status,
            kind: e.kind,
            title: 'Edición',
            pieces: pieces.length,
            totalSeconds: pieces.length * 120,
            publishedAt: e.status === 'published' ? '2026-12-16T09:00:00Z' : null,
          }
        : null,
      editorNote:
        e?.kind === 'reduced'
          ? 'Hoy publicamos una edición reducida: preferimos menos piezas a rebajar el listón.'
          : null,
      pieces,
      rationale: e
        ? {
            automatic: true,
            selected: pieces.map((p) => ({
              articleId: p.articleId,
              headline: p.headline,
              slot: p.slot,
              reason: 'Reserva educativa por orden de llegada.',
            })),
            excluded: [],
            expired: [],
          }
        : null,
      available,
      canPrepare: !e || e.status !== 'published',
      canPublish: isToday && e?.status === 'ready',
      rules: {
        minPieces: 4,
        minReducedPieces: 3,
        maxPieces: 6,
        maxPerCategory: 2,
        maxNews: 2,
        maxBriefs: 1,
        maxTotalSeconds: 720,
        newsMaxAgeHours: 48,
      },
    };
  }

  private settings() {
    const values = {
      composition: {
        minPieces: 4,
        minReducedPieces: 3,
        maxPieces: 6,
        maxPerCategory: 2,
        maxNews: 2,
        maxBriefs: 1,
        maxTotalSeconds: 720,
        newsMaxAgeHours: 48,
      },
      quality: { approveThreshold: 0.75, rejectThreshold: 0.5, autoApprove: false },
      budget: { dailyUsd: 5, monthlyUsd: 100, maxArticlesPerDay: 20 },
      generation: { newsPerRun: 3, ephemeridesPerRun: 2, evergreenPerRun: 2, minRelevance: 0.6 },
      archive: { readingPolicy: 'sharedDailyBudget' },
    };
    return {
      values,
      defaults: values,
      version: this.settingsVersion,
      updatedAt: null,
      updatedBy: null,
    };
  }

  async install(context: BrowserContext) {
    await context.route('**/api/v1/categories', (r) => r.fulfill({ json: CATEGORIES }));
    await context.route('**/api/v1/auth/refresh', (r) =>
      r.fulfill({
        json: {
          accessToken: 'token-de-prueba',
          accessTokenExpiresAt: '2099-01-01T00:00:00Z',
          user: {
            id: 'u-editor',
            email: 'editora@example.com',
            displayName: 'Editora',
            roles: this.roles,
            mfaEnabled: this.mfa,
          },
          mfa: this.mfa,
        },
      }),
    );
    await context.route('**/api/v1/auth/mfa', (r) =>
      r.fulfill({
        json: { enabled: this.mfa, required: true, recoveryCodesLeft: this.mfa ? 10 : 0 },
      }),
    );
    await context.route('**/api/v1/reading/status', (r) =>
      r.fulfill({
        json: {
          remainingSeconds: 600,
          consumedSeconds: 0,
          state: 'available',
          usageDate: TODAY,
          resetsAt: '2026-12-16T23:00:00Z',
          serverTime: '2026-12-16T10:00:00Z',
        },
      }),
    );
    await context.route('**/api/v1/admin/overview', (r) => {
      const pending = this.articles.filter((a) => a.status === 'pendingReview').length;
      return r.fulfill({
        json: {
          today: TODAY,
          current:
            this.edition?.status === 'published'
              ? {
                  editionDate: TODAY,
                  number: 12,
                  status: 'published',
                  kind: this.edition.kind,
                  pieces: this.edition.pieces.length,
                }
              : {
                  editionDate: '2026-12-15',
                  number: 11,
                  status: 'published',
                  kind: 'full',
                  pieces: 4,
                },
          todayEdition: null,
          tomorrow: null,
          articlesByStatus: {
            pendingReview: pending,
            approved: this.articles.filter((a) => a.status === 'approved').length,
          },
          educationalReserve: 1,
          reserveTarget: 10,
          ai: {
            spentTodayUsd: 0.42,
            dailyBudgetUsd: 5,
            spentMonthUsd: 3.1,
            monthlyBudgetUsd: 100,
            callsToday: 7,
            failuresToday: 0,
            budgetRefusalsToday: 0,
            lastCallAt: null,
            lastOutcome: null,
            todayByOperation: [],
            recentErrors: [],
          },
          alerts: pending > 0 ? [`${pending} artículo(s) esperan revisión.`] : [],
        },
      });
    });
    await context.route(/\/api\/v1\/admin\/articles(\?.*)?$/, (r) => {
      const status = new URL(r.request().url()).searchParams.get('status');
      const items = this.articles
        .filter((a) => !status || a.status === status)
        .map((a) => ({
          id: a.id,
          slug: a.id,
          headline: a.headline,
          kind: 'explainer',
          status: a.status,
          category: a.category,
          qualityScore: 0.82,
          isSensitive: false,
          readingTimeSeconds: 120,
          keyClaims: 1,
          unbackedKeyClaims: a.backed ? 0 : 1,
          origin: 'topic',
          updatedAt: '2026-12-16T08:00:00Z',
        }));
      return r.fulfill({ json: { items, nextCursor: null } });
    });
    await context.route(/\/api\/v1\/admin\/articles\/[^/]+$/, (r) => {
      const id = new URL(r.request().url()).pathname.split('/').pop()!;
      return r.fulfill({ json: this.detail(this.articles.find((a) => a.id === id)!) });
    });
    await context.route(/\/api\/v1\/admin\/articles\/[^/]+\/review$/, (r) => {
      const id = new URL(r.request().url()).pathname.split('/')[5];
      const a = this.articles.find((x) => x.id === id)!;
      const body = r.request().postDataJSON() as { decision: string; notes: string | null };
      this.decisions.push({ id, ...body });
      if (body.decision === 'approve' && !a.backed)
        return problem(
          r,
          422,
          'unbacked-key-claims',
          'Hay afirmaciones clave sin respaldo verificado en las fuentes.',
        );
      a.status =
        body.decision === 'approve'
          ? 'approved'
          : body.decision === 'reject'
            ? 'rejected'
            : body.decision === 'archive'
              ? 'archived'
              : 'pendingReview';
      return r.fulfill({ json: this.detail(a) });
    });
    await context.route(/\/api\/v1\/admin\/articles\/[^/]+\/claims\/[^/]+\/verify$/, (r) => {
      const id = new URL(r.request().url()).pathname.split('/')[5];
      const a = this.articles.find((x) => x.id === id)!;
      a.backed = true;
      return r.fulfill({ json: this.detail(a) });
    });
    await context.route(/\/api\/v1\/admin\/editions(\?.*)?$/, (r) =>
      r.fulfill({
        json: {
          items: [
            {
              id: 'e-0',
              editionDate: '2026-12-15',
              number: 11,
              status: 'published',
              kind: 'full',
              title: 'Edición',
              pieces: 4,
              totalSeconds: 480,
              publishedAt: '2026-12-15T00:00:05Z',
            },
          ],
          nextCursor: null,
        },
      }),
    );
    await context.route(/\/api\/v1\/admin\/editions\/\d{4}-\d{2}-\d{2}$/, (r) => {
      const date = new URL(r.request().url()).pathname.split('/').pop()!;
      return r.fulfill({ json: this.editionDetail(date) });
    });
    await context.route(/\/api\/v1\/admin\/editions\/\d{4}-\d{2}-\d{2}\/prepare$/, (r) => {
      const date = new URL(r.request().url()).pathname.split('/')[5];
      const approved = this.articles.filter((a) => a.status === 'approved').map((a) => a.id);
      this.edition = {
        status: 'ready',
        kind: approved.length >= 4 ? 'full' : 'reduced',
        pieces: approved,
      };
      return r.fulfill({
        json: {
          result: {
            editionDate: date,
            editionId: 'e-1',
            kind: this.edition.kind,
            pieces: approved.length,
            totalSeconds: approved.length * 120,
            expired: 0,
            changed: true,
            message: `Edición del ${date} lista: ${approved.length} piezas.`,
          },
          detail: this.editionDetail(date),
        },
      });
    });
    await context.route(/\/api\/v1\/admin\/editions\/\d{4}-\d{2}-\d{2}\/publish$/, (r) => {
      const date = new URL(r.request().url()).pathname.split('/')[5];
      const body = r.request().postDataJSON() as { confirmReduced: boolean };
      if (this.edition?.kind === 'reduced' && !body.confirmReduced)
        return problem(r, 422, 'reduced-confirmation-required', 'Confirma la edición reducida.');
      this.edition!.status = 'published';
      for (const id of this.edition!.pieces)
        this.articles.find((a) => a.id === id)!.status = 'published';
      return r.fulfill({
        json: { published: true, alreadyPublished: false, detail: this.editionDetail(date) },
      });
    });
    await context.route('**/api/v1/admin/settings', (r) => {
      if (r.request().method() === 'GET') return r.fulfill({ json: this.settings() });
      if (this.settingsConflict)
        return problem(
          r,
          409,
          'settings-version-conflict',
          'Otra persona ha cambiado los ajustes. Recarga la página y vuelve a aplicar tus cambios.',
        );
      this.settingsVersion++;
      return r.fulfill({ json: this.settings() });
    });
    await context.route(/\/api\/v1\/admin\/runs(\?.*)?$/, (r) => {
      const job = new URL(r.request().url()).searchParams.get('job');
      return r.fulfill({
        json: { items: this.runs.filter((x) => !job || x.kind === job), nextCursor: null },
      });
    });
    await context.route(/\/api\/v1\/admin\/jobs\/[^/]+\/trigger$/, (r) => {
      const jobKey = r.request().url().split('/').at(-2)!;
      const requestId = r.request().headers()['idempotency-key'] ?? 'sin-clave';
      this.triggered.push(jobKey);
      this.runs.unshift({
        id: `run-${this.runs.length + 1}`,
        kind: jobKey,
        trigger: 'manual',
        triggeredBy: 'u-admin',
        idempotencyKey: `manual:${requestId}`,
        status: 'succeeded',
        startedAt: '2026-12-15T10:01:00Z',
        finishedAt: '2026-12-15T10:01:02Z',
        itemsIn: 4,
        itemsOut: 4,
        errorSummary: '',
        details: null,
      });
      return r.fulfill({ status: 202, json: { jobKey, requestId, accepted: true } });
    });
    await context.route('**/api/v1/admin/ai/status', (r) => r.fulfill({ json: AI_STATUS }));
    await context.route(/\/api\/v1\/admin\/audit-logs(\?.*)?$/, (r) =>
      r.fulfill({
        json: {
          items: [
            {
              id: 1,
              occurredAt: '2026-12-15T09:00:00Z',
              actorId: 'u-admin',
              actorRole: 'Admin',
              action: 'settings.update',
              entityType: 'settings',
              entityId: 'editorial',
              before: null,
              after: '{"version":1}',
              ip: '127.0.0.1',
              correlationId: null,
            },
          ],
          nextCursor: null,
        },
      }),
    );
    await context.route('**/api/v1/admin/sources', (r) =>
      r.fulfill({
        json: [
          {
            id: 'src-1',
            name: 'Wikidata · efemérides',
            connector: 'wikidataOnThisDay',
            homepageUrl: 'https://www.wikidata.org/',
            licenseType: 'cc0',
            licenseVerifiedAt: '2026-12-01T10:00:00Z',
            usageMode: 'summaryOnly',
            isEnabled: true,
            disabledReason: '',
            lastSucceededAt: '2026-12-15T05:00:00Z',
            consecutiveFailures: 0,
            lastError: '',
          },
        ],
      }),
    );
    await context.route(/\/api\/v1\/admin\/users(\?.*)?$/, (r) =>
      r.fulfill({
        json: {
          items: [
            {
              id: 'u-1',
              email: 'lectora@example.com',
              displayName: 'Lectora',
              role: 'Reader',
              emailConfirmed: true,
              blocked: false,
              blockedReason: null,
              createdAt: '2026-12-01T10:00:00Z',
              lastLoginAt: '2026-12-15T08:00:00Z',
              mfaEnabled: false,
            },
          ],
          nextCursor: null,
        },
      }),
    );
  }
}

const AI_STATUS = {
  spentTodayUsd: 0.42,
  dailyBudgetUsd: 5,
  spentMonthUsd: 3.1,
  monthlyBudgetUsd: 100,
  callsToday: 7,
  failuresToday: 0,
  budgetRefusalsToday: 0,
  lastCallAt: '2026-12-15T05:10:00Z',
  lastOutcome: 'succeeded',
  todayByOperation: [{ operation: 'draft', calls: 4, failures: 0, costUsd: 0.3 }],
  recentErrors: [],
};
