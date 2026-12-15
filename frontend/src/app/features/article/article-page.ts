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
import { Article, Question, readingMinutes } from '../../core/reading/reading.models';
import { CategoryKicker } from '../../shared/ui/category-kicker/category-kicker';
import { ProseText } from '../../shared/ui/prose-text/prose-text';

/**
 * Artículo de la edición (docs/UX_UI.md §4.3). Al abrirse inicia una sesión de lectura: el reloj
 * avanza solo mientras se lee. Al agotarse el tiempo, la sesión lleva a la pantalla de cierre.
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

  private readonly api = inject(ReadingApi);
  private readonly router = inject(Router);
  protected readonly session = inject(ReaderSession);

  protected readonly article = signal<Article | null>(null);
  protected readonly state = signal<'loading' | 'ready' | 'missing' | 'error'>('loading');
  protected readonly saving = signal(false);
  protected readonly choices = signal<Record<string, number>>({});
  protected readonly answering = signal<string | null>(null);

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
    effect(() => void this.load(this.slug()));
    effect(() => {
      const end = this.end()?.nativeElement;
      this.observer?.disconnect();
      if (!end || typeof IntersectionObserver === 'undefined') return;
      this.observer = new IntersectionObserver((entries) => {
        if (entries.some((e) => e.isIntersecting)) this.session.markReachedEnd();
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

  private async load(slug: string): Promise<void> {
    this.state.set('loading');
    this.article.set(null);
    this.choices.set({});
    try {
      const article = await this.api.article(slug);
      this.article.set(article);
      this.state.set('ready');
      await this.session.start(article.id);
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
