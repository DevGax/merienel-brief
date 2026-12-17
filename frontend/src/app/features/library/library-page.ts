import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';

import { ReadingApi } from '../../core/reading/reading-api';
import {
  LibraryItem,
  articleLink,
  longDate,
  readingMinutes,
} from '../../core/reading/reading.models';
import { CategoryKicker } from '../../shared/ui/category-kicker/category-kicker';

type Tab = 'history' | 'saved';

/**
 * Biblioteca (docs/UX_UI.md §4.6): historial y guardados, siempre consultables. Solo titulares y
 * resúmenes: abrir un artículo sigue las reglas de lectura del día o, si su edición ya pasó, las
 * del archivo (M8).
 */
@Component({
  selector: 'mb-library-page',
  imports: [RouterLink, CategoryKicker],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <h1>Tu biblioteca</h1>
    <div class="tabs" role="tablist" aria-label="Biblioteca">
      <button
        type="button"
        role="tab"
        id="tab-history"
        aria-controls="panel"
        [attr.aria-selected]="tab() === 'history'"
        [tabindex]="tab() === 'history' ? 0 : -1"
        (click)="select('history')"
        (keydown.arrowRight)="select('saved', true)"
      >
        Historial
      </button>
      <button
        type="button"
        role="tab"
        id="tab-saved"
        aria-controls="panel"
        [attr.aria-selected]="tab() === 'saved'"
        [tabindex]="tab() === 'saved' ? 0 : -1"
        (click)="select('saved')"
        (keydown.arrowLeft)="select('history', true)"
      >
        Guardados
      </button>
    </div>

    <section id="panel" role="tabpanel" [attr.aria-labelledby]="'tab-' + tab()">
      @if (items(); as list) {
        @if (list.length === 0) {
          <p class="empty">
            {{
              tab() === 'history'
                ? 'Todavía no has leído nada. Empieza por la edición de hoy.'
                : 'No has guardado ningún artículo.'
            }}
            <a routerLink="/hoy">Ir a la edición</a>
          </p>
        } @else {
          <ul>
            @for (item of list; track item.articleId) {
              <li>
                <mb-category-kicker
                  [name]="item.category.name"
                  [accent]="item.category.accentToken"
                />
                <h2>
                  @if (link(item); as href) {
                    <a [routerLink]="href">{{ item.headline }}</a>
                  } @else {
                    {{ item.headline }}
                  }
                </h2>
                <p class="summary">{{ item.summary }}</p>
                <p class="meta">
                  {{ minutes(item) }} min ·
                  @if (tab() === 'history') {
                    leído el {{ date(item.at) }}{{ item.completed ? ' · hasta el final' : '' }}
                  } @else {
                    guardado el {{ date(item.at) }}
                  }
                  @if (!item.inCurrentEdition && item.editionDate) {
                    · edición del {{ day(item.editionDate) }}
                  } @else if (!item.inCurrentEdition) {
                    · ya no está publicado
                  }
                </p>
              </li>
            }
          </ul>
        }
      } @else if (failed()) {
        <p role="alert">No se ha podido cargar la biblioteca.</p>
      } @else {
        <p role="status">Cargando…</p>
      }
    </section>
  `,
  styles: `
    :host {
      display: block;
      max-inline-size: var(--container-narrow);
      margin-inline: auto;
      padding: var(--sp-8) var(--gutter) var(--sp-9);
    }
    h1 {
      font-size: var(--fs-h1);
      font-variation-settings: 'opsz' 72;
    }
    .tabs {
      display: flex;
      gap: var(--sp-2);
      border-bottom: var(--rule-thin);
      margin-block: var(--sp-5);
    }
    [role='tab'] {
      min-block-size: 44px;
      padding: var(--sp-2) var(--sp-4);
      border: 0;
      border-bottom: 2px solid transparent;
      background: none;
      color: var(--c-ink-2);
      font-family: var(--font-sans);
      font-size: var(--fs-ui);
      cursor: pointer;
    }
    [role='tab'][aria-selected='true'] {
      border-bottom-color: var(--c-ink);
      color: var(--c-ink);
      font-weight: 600;
    }
    ul {
      list-style: none;
      margin: 0;
      padding: 0;
    }
    li {
      padding-block: var(--sp-5);
      border-bottom: var(--rule-thin);
    }
    h2 {
      margin: var(--sp-2) 0;
      font-size: var(--fs-h3);
    }
    h2 a {
      color: inherit;
    }
    .summary {
      margin: 0 0 var(--sp-2);
      color: var(--c-ink-2);
    }
    .meta,
    .empty {
      margin: 0;
      font-family: var(--font-sans);
      font-size: var(--fs-meta);
      color: var(--c-ink-3);
    }
    .empty {
      font-size: var(--fs-ui);
      color: var(--c-ink-2);
    }
  `,
})
export class LibraryPage {
  private readonly api = inject(ReadingApi);

  protected readonly tab = signal<Tab>('history');
  protected readonly items = signal<LibraryItem[] | null>(null);
  protected readonly failed = signal(false);

  private readonly formatter = new Intl.DateTimeFormat('es-ES', { day: 'numeric', month: 'long' });

  constructor() {
    void this.load();
  }

  protected select(tab: Tab, focus = false): void {
    if (focus) {
      (globalThis.document?.getElementById(`tab-${tab}`) as HTMLElement | null)?.focus();
    }
    if (this.tab() === tab) return;
    this.tab.set(tab);
    void this.load();
  }

  protected minutes(item: LibraryItem): number {
    return readingMinutes(item.readingTimeSeconds);
  }

  protected link(item: LibraryItem): string | null {
    return articleLink(item);
  }

  protected day(isoDate: string): string {
    return longDate(isoDate);
  }

  protected date(value: string): string {
    return this.formatter.format(new Date(value));
  }

  private async load(): Promise<void> {
    this.items.set(null);
    this.failed.set(false);
    try {
      this.items.set(this.tab() === 'history' ? await this.api.history() : await this.api.saved());
    } catch {
      this.failed.set(true);
    }
  }
}
