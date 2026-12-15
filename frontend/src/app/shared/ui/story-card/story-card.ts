import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { RouterLink } from '@angular/router';

import { CategoryKicker } from '../category-kicker/category-kicker';

export interface StoryCardData {
  categoryName: string;
  accentToken: string;
  headline: string;
  deck: string;
  minutes: number;
  source?: string;
  sourceUrl?: string;
}

/** Tarjeta de pieza editorial: cintillo, titular, entradilla y tiempo de lectura. */
@Component({
  selector: 'mb-story-card',
  imports: [CategoryKicker, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { '[class]': 'variant()' },
  template: `
    <article [attr.aria-labelledby]="headingId()">
      @if (label()) {
        <p class="label">{{ label() }}</p>
      }
      <mb-category-kicker [name]="story().categoryName" [accent]="story().accentToken" />
      <h3 [id]="headingId()">
        @if (link()) {
          <a [routerLink]="link()">{{ story().headline }}</a>
        } @else {
          {{ story().headline }}
        }
      </h3>
      <p class="deck">{{ story().deck }}</p>
      <p class="meta">
        <span>{{ story().minutes }} min de lectura</span>
        @if (read()) {
          <span aria-hidden="true"> · </span>
          <span class="read">Leído</span>
        }
        @if (story().source) {
          <span aria-hidden="true"> · </span>
          @if (story().sourceUrl) {
            <a [href]="story().sourceUrl" rel="noopener" target="_blank"
              >Fuente: {{ story().source
              }}<span class="visually-hidden"> (se abre en una pestaña nueva)</span></a
            >
          } @else {
            <span>Fuente: {{ story().source }}</span>
          }
        }
      </p>
    </article>
  `,
  styles: `
    :host {
      display: block;
    }
    article {
      display: grid;
      gap: var(--sp-3);
    }
    .label {
      justify-self: start;
      margin: 0;
      padding: 0.1rem var(--sp-2);
      border: 1px solid var(--c-ink-3);
      font-family: var(--font-sans);
      font-size: 0.6875rem;
      letter-spacing: 0.12em;
      text-transform: uppercase;
      color: var(--c-ink-3);
    }
    h3 {
      margin: 0;
      font-size: var(--fs-h3);
      font-weight: 600;
      font-variation-settings: 'opsz' 36;
    }
    :host(.lead) h3 {
      font-size: var(--fs-h1);
      font-variation-settings: 'opsz' 72;
      letter-spacing: -0.01em;
    }
    .deck {
      margin: 0;
      color: var(--c-ink-2);
    }
    :host(.lead) .deck {
      font-size: 1.25rem;
    }
    .meta {
      margin: 0;
      font-family: var(--font-sans);
      font-size: var(--fs-meta);
      color: var(--c-ink-3);
      font-variant-numeric: lining-nums;
    }
    .meta a {
      color: inherit;
    }
    h3 a {
      color: inherit;
      text-decoration: none;
    }
    h3 a:hover {
      text-decoration: underline;
      text-decoration-thickness: 1px;
    }
    h3 a:focus-visible {
      outline-offset: 4px;
    }
    .read {
      color: var(--c-moss);
      font-weight: 600;
    }
  `,
})
export class StoryCard {
  readonly story = input.required<StoryCardData>();
  readonly variant = input<'lead' | 'side' | 'grid'>('grid');
  readonly label = input<string>();
  /** Ruta interna del artículo: convierte el titular en enlace. */
  readonly link = input<string>();
  /** Marca de lectura sutil (docs/UX_UI.md §4.2). */
  readonly read = input(false);

  protected readonly headingId = () =>
    'story-' +
    this.story()
      .headline.toLowerCase()
      .normalize('NFD')
      .replace(/[^a-z0-9]+/g, '-')
      .replace(/^-|-$/g, '');
}
