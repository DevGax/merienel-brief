import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  inject,
  input,
  signal,
} from '@angular/core';
import { RouterLink } from '@angular/router';

import { problemCode, problemOf } from '../../core/api/problem';
import { ReadingApi } from '../../core/reading/reading-api';
import {
  ArchiveReadingPolicy,
  ArticleCard,
  Edition,
  readingMinutes,
} from '../../core/reading/reading.models';
import { StoryCard, StoryCardData } from '../../shared/ui/story-card/story-card';

/**
 * Portada de la edición (docs/UX_UI.md §4.2): la misma para todos; el filtro solo cambia la vista.
 * Con `fecha` (`/archivo/:fecha`, M8) muestra una edición pasada del archivo.
 */
@Component({
  selector: 'mb-edition-page',
  imports: [RouterLink, StoryCard],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './edition-page.html',
  styleUrl: './edition-page.css',
})
export class EditionPage {
  private readonly api = inject(ReadingApi);

  /** Parámetro `/archivo/:fecha`; ausente en la edición de hoy. */
  readonly fecha = input<string>();

  protected readonly edition = signal<Edition | null>(null);
  protected readonly state = signal<'loading' | 'ready' | 'empty' | 'error'>('loading');
  protected readonly filter = signal<string | null>(null);
  protected readonly policy = signal<ArchiveReadingPolicy | null>(null);
  protected readonly base = computed(() => {
    const fecha = this.fecha();
    return fecha ? `/archivo/${fecha}` : '/hoy';
  });

  protected readonly categories = computed(() => {
    const seen = new Map<string, string>();
    for (const card of this.edition()?.articles ?? [])
      seen.set(card.category.slug, card.category.name);
    return [...seen].map(([slug, name]) => ({ slug, name }));
  });

  protected readonly visible = computed(() => {
    const filter = this.filter();
    const cards = this.edition()?.articles ?? [];
    return filter ? cards.filter((c) => c.category.slug === filter) : cards;
  });

  protected readonly lead = computed(() =>
    this.filter() ? null : (this.visible().find((c) => c.slot === 'lead') ?? null),
  );
  protected readonly rest = computed(() => this.visible().filter((c) => c !== this.lead()));
  protected readonly readCount = computed(
    () => (this.edition()?.articles ?? []).filter((c) => c.read).length,
  );
  protected readonly totalMinutes = computed(() =>
    readingMinutes((this.edition()?.articles ?? []).reduce((s, c) => s + c.readingTimeSeconds, 0)),
  );

  protected readonly dateline = computed(() => {
    const edition = this.edition();
    if (!edition) return '';
    const text = new Intl.DateTimeFormat('es-ES', {
      weekday: 'long',
      day: 'numeric',
      month: 'long',
      year: 'numeric',
      timeZone: 'UTC',
    }).format(new Date(`${edition.editionDate}T00:00:00Z`));
    return text.charAt(0).toUpperCase() + text.slice(1);
  });

  constructor() {
    effect(() => void this.load(this.fecha()));
  }

  protected card(card: ArticleCard): StoryCardData {
    return {
      categoryName: card.category.name,
      accentToken: card.category.accentToken,
      headline: card.headline,
      deck: card.summary,
      minutes: readingMinutes(card.readingTimeSeconds),
    };
  }

  protected toggle(slug: string): void {
    this.filter.update((current) => (current === slug ? null : slug));
  }

  private async load(fecha: string | undefined): Promise<void> {
    this.state.set('loading');
    this.filter.set(null);
    try {
      if (fecha) {
        const archived = await this.api.archiveEdition(fecha);
        this.policy.set(archived.readingPolicy);
        this.edition.set(archived);
      } else {
        this.edition.set(await this.api.edition());
      }
      this.state.set('ready');
    } catch (error) {
      const problem = problemOf(error);
      this.state.set(
        problemCode(problem) === 'no-edition' || problem?.status === 404 ? 'empty' : 'error',
      );
    }
  }
}
