import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';

import { ReadingApi } from '../../core/reading/reading-api';
import { ReadingTimer, formatRemaining } from '../../core/reading/reading-timer';
import { ClosingSummary } from '../../core/reading/reading.models';
import { CategoryKicker } from '../../shared/ui/category-kicker/category-kicker';
import { SectorDial } from '../../shared/ui/sector-dial/sector-dial';

/**
 * Pantalla de cierre (docs/UX_UI.md §4.5): una contraportada, no un muro. Lo leído, lo aprendido
 * (datos clave ya presentes en los artículos, nada generado ahora) y cuándo se renuevan los minutos.
 */
@Component({
  selector: 'mb-closing-page',
  imports: [RouterLink, CategoryKicker, SectorDial],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (summary(); as s) {
      <section class="cover">
        <mb-sector-dial class="dial" [minutes]="dialMinutes()" />
        @if (s.status.state === 'exhausted') {
          <h1>Has completado tu edición de hoy</h1>
        } @else {
          <h1>Tu lectura de hoy</h1>
          <p class="deck">
            Te quedan {{ remaining() }}. Puedes volver a <a routerLink="/hoy">la edición</a> cuando
            quieras.
          </p>
        }
        <p class="next" data-testid="next-reset">
          Tus diez minutos se renuevan a las {{ resetTime() }} ({{ resetIn() }}).
        </p>
      </section>

      @if (s.articles.length) {
        <section aria-labelledby="leido">
          <h2 id="leido">Lo que has leído</h2>
          <ul class="read">
            @for (a of s.articles; track a.id) {
              <li>
                <mb-category-kicker [name]="a.categoryName" [accent]="a.categoryAccentToken" />
                <p class="headline">{{ a.headline }}</p>
              </li>
            }
          </ul>
        </section>
      }

      @if (s.learned.length) {
        <section aria-labelledby="aprendido">
          <h2 id="aprendido">Lo que hoy has aprendido</h2>
          <ul class="learned">
            @for (l of s.learned; track l.fact) {
              <li>{{ l.fact }}</li>
            }
          </ul>
        </section>
      }

      @if (s.answers.length) {
        <section aria-labelledby="repaso">
          <h2 id="repaso">Tus respuestas</h2>
          <ul class="answers">
            @for (answer of s.answers; track answer.prompt) {
              <li>
                <p class="prompt">{{ answer.prompt }}</p>
                <p>
                  Respondiste «{{ answer.selectedOption }}».
                  @if (!answer.isCorrect) {
                    La respuesta era «{{ answer.correctOption }}».
                  }
                </p>
              </li>
            }
          </ul>
        </section>
      }

      <p class="links">
        <a routerLink="/biblioteca">Tu biblioteca</a> · <a routerLink="/archivo">El archivo</a> ·
        <a routerLink="/perfil">Tu cuenta</a>
      </p>
    } @else if (failed()) {
      <p role="alert">No se ha podido cargar el resumen. Inténtalo de nuevo más tarde.</p>
    } @else {
      <p role="status">Cargando…</p>
    }
  `,
  styles: `
    :host {
      display: block;
      max-inline-size: var(--container-narrow);
      margin-inline: auto;
      padding: var(--sp-8) var(--gutter) var(--sp-9);
    }
    .cover {
      text-align: center;
      padding-block-end: var(--sp-7);
      border-bottom: var(--rule-strong);
    }
    .dial {
      inline-size: min(12rem, 50vw);
      margin: 0 auto var(--sp-6);
    }
    h1 {
      font-size: var(--fs-h1);
      font-variation-settings: 'opsz' 72;
      font-style: italic;
      font-weight: 400;
    }
    .deck {
      color: var(--c-ink-2);
    }
    .next,
    .links {
      font-family: var(--font-sans);
      font-size: var(--fs-ui);
      color: var(--c-ink-2);
    }
    section + section {
      margin-block-start: var(--sp-7);
    }
    h2 {
      margin: var(--sp-7) 0 var(--sp-4);
      font-family: var(--font-sans);
      font-size: var(--fs-meta);
      font-weight: 600;
      letter-spacing: 0.12em;
      text-transform: uppercase;
      color: var(--c-ink-2);
    }
    ul {
      margin: 0;
      padding: 0;
      list-style: none;
    }
    .read li,
    .answers li {
      padding-block: var(--sp-3);
      border-bottom: var(--rule-thin);
    }
    .headline,
    .prompt {
      margin: var(--sp-2) 0 0;
      font-weight: 600;
    }
    .answers p {
      margin: var(--sp-1) 0 0;
    }
    .learned li {
      padding-inline-start: var(--sp-4);
      border-inline-start: 2px solid var(--c-accent);
    }
    .learned li + li {
      margin-block-start: var(--sp-4);
    }
    .links {
      margin-block-start: var(--sp-8);
      padding-block-start: var(--sp-5);
      border-top: var(--rule-thin);
    }
  `,
})
export class ClosingPage {
  private readonly api = inject(ReadingApi);
  private readonly timer = inject(ReadingTimer);

  protected readonly summary = signal<ClosingSummary | null>(null);
  protected readonly failed = signal(false);

  protected readonly dialMinutes = computed(() => {
    const status = this.summary()?.status;
    return status ? status.consumedSeconds / 60 : 0;
  });
  protected readonly remaining = computed(() =>
    formatRemaining(this.summary()?.status.remainingSeconds ?? 0, true),
  );
  protected readonly resetTime = computed(() => {
    const at = this.summary()?.status.resetsAt;
    return at
      ? new Intl.DateTimeFormat('es-ES', { hour: '2-digit', minute: '2-digit' }).format(
          new Date(at),
        )
      : '';
  });
  protected readonly resetIn = computed(() => {
    const status = this.summary()?.status;
    if (!status) return '';
    const minutes = Math.max(
      0,
      Math.round((Date.parse(status.resetsAt) - Date.parse(status.serverTime)) / 60_000),
    );
    const hours = Math.floor(minutes / 60);
    return hours > 0 ? `en ${hours} h ${minutes % 60} min` : `en ${minutes} min`;
  });

  constructor() {
    this.api.closingSummary().then(
      (summary) => {
        this.summary.set(summary);
        this.timer.update(summary.status);
      },
      () => this.failed.set(true),
    );
  }
}
