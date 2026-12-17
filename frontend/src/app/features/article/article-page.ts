import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  ElementRef,
  computed,
  effect,
  inject,
  input,
  signal,
  viewChild,
} from '@angular/core';
import { Router, RouterLink } from '@angular/router';

import { problemCode, problemOf } from '../../core/api/problem';
import { ActivityMonitor } from '../../core/reading/activity-monitor';
import { ReaderSession } from '../../core/reading/reader-session';
import { ReadingApi } from '../../core/reading/reading-api';
import { Article, Question, longDate, readingMinutes } from '../../core/reading/reading.models';
import { CategoryKicker } from '../../shared/ui/category-kicker/category-kicker';
import { ProseText } from '../../shared/ui/prose-text/prose-text';

/**
 * Artículo de la edición (docs/UX_UI.md §4.3). Al abrirse inicia una sesión de lectura: el reloj
 * avanza solo mientras se lee. Al agotarse el tiempo, la sesión lleva a la pantalla de cierre.
 * La misma página sirve el archivo (`/archivo/:fecha/:slug`, M8): allí solo hay sesión si la
 * política del archivo comparte los diez minutos del día (`metered`).
 */
@Component({
  selector: 'mb-article-page',
  imports: [RouterLink, CategoryKicker, ProseText],
  providers: [ActivityMonitor, ReaderSession],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './article-page.html',
  styleUrl: './article-page.css',
})
export class ArticlePage {
  /** Parámetro de ruta `/hoy/:slug`. */
  readonly slug = input.required<string>();
  /** Parámetro `/archivo/:fecha/:slug`; ausente en la edición del día. */
  readonly fecha = input<string>();

  private readonly api = inject(ReadingApi);
  private readonly router = inject(Router);
  protected readonly session = inject(ReaderSession);

  protected readonly article = signal<Article | null>(null);
  protected readonly state = signal<'loading' | 'ready' | 'missing' | 'error'>('loading');
  protected readonly saving = signal(false);
  protected readonly choices = signal<Record<string, number>>({});
  protected readonly answering = signal<string | null>(null);

  /** Raíz de los enlaces de esta lectura: la edición de hoy o la edición del archivo. */
  protected readonly base = computed(() => {
    const fecha = this.fecha();
    return fecha ? `/archivo/${fecha}` : '/hoy';
  });
  protected readonly backLabel = computed(() => {
    const fecha = this.fecha();
    return fecha ? `Edición del ${longDate(fecha)}` : 'Edición de hoy';
  });
  protected readonly metered = computed(() => this.article()?.metered ?? true);

  protected readonly minutes = computed(() =>
    readingMinutes(this.article()?.readingTimeSeconds ?? 0),
  );
  protected readonly published = computed(() => {
    const article = this.article();
    return article
      ? new Intl.DateTimeFormat('es-ES', { day: 'numeric', month: 'long', year: 'numeric' }).format(
          new Date(article.publishedAt),
        )
      : '';
  });

  private readonly end = viewChild<ElementRef<HTMLElement>>('end');
  private observer: IntersectionObserver | null = null;

  constructor() {
    effect(() => void this.load(this.slug(), this.fecha()));
    effect(() => {
      const end = this.end()?.nativeElement;
      this.observer?.disconnect();
      if (!end || typeof IntersectionObserver === 'undefined') return;
      this.observer = new IntersectionObserver((entries) => {
        if (entries.some((e) => e.isIntersecting) && this.metered()) this.session.markReachedEnd();
      });
      this.observer.observe(end);
    });
    inject(DestroyRef).onDestroy(() => this.observer?.disconnect());
  }

  protected sourceLabel(role: string): string {
    return role === 'primary'
      ? 'Fuente principal'
      : role === 'corroborating'
        ? 'Contraste'
        : 'Contexto';
  }

  protected choose(question: Question, option: number): void {
    this.choices.update((c) => ({ ...c, [question.id]: option }));
  }

  protected async answer(question: Question): Promise<void> {
    const article = this.article();
    const choice = this.choices()[question.id];
    if (!article || choice === undefined) return;
    this.answering.set(question.id);
    try {
      const result = await this.api.answer(article.id, question.id, choice);
      this.article.set({
        ...article,
        questions: article.questions.map((q) =>
          q.id === question.id ? { ...q, answer: result } : q,
        ),
      });
    } finally {
      this.answering.set(null);
    }
  }

  protected async toggleSaved(): Promise<void> {
    const article = this.article();
    if (!article) return;
    this.saving.set(true);
    try {
      if (article.saved) await this.api.unsave(article.id);
      else await this.api.save(article.id);
      this.article.set({ ...article, saved: !article.saved });
    } finally {
      this.saving.set(false);
    }
  }

  private async load(slug: string, fecha: string | undefined): Promise<void> {
    this.state.set('loading');
    this.article.set(null);
    this.choices.set({});
    try {
      const article = fecha ? await this.api.archiveArticle(slug) : await this.api.article(slug);
      // Un enlace del archivo con una fecha que no es la de su edición se corrige sin recargar.
      if (fecha && article.editionDate !== fecha) {
        await this.router.navigateByUrl(`/archivo/${article.editionDate}/${article.slug}`, {
          replaceUrl: true,
        });
        return;
      }
      this.article.set(article);
      this.state.set('ready');
      if (article.metered) await this.session.start(article.id);
    } catch (error) {
      const problem = problemOf(error);
      if (problemCode(problem) === 'daily-limit-reached') {
        await this.router.navigateByUrl('/cierre');
        return;
      }
      this.state.set(problem?.status === 404 ? 'missing' : 'error');
    }
  }
}
