import { ChangeDetectionStrategy, Component, computed, effect, inject } from '@angular/core';
import { RouterLink } from '@angular/router';

import { AuthService } from '../../../core/auth/auth.service';
import { ReadingApi } from '../../../core/reading/reading-api';
import { ReadingTimer, formatRemaining } from '../../../core/reading/reading-timer';
import { SectorDial } from '../sector-dial/sector-dial';

/**
 * Temporizador de la cabecera (docs/UX_UI.md §4.4): informa sin presionar. `role="timer"` con
 * `aria-live="off"`; solo se anuncian los 5 min, el último minuto y el agotamiento.
 */
@Component({
  selector: 'mb-reading-timer',
  imports: [RouterLink, SectorDial],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (remaining(); as seconds) {
      <a
        class="timer"
        [routerLink]="exhausted() ? '/cierre' : '/hoy'"
        role="timer"
        aria-live="off"
        [attr.aria-label]="label()"
        [title]="label()"
        [class.reading]="timer.reading()"
        data-testid="reading-timer"
      >
        <mb-sector-dial class="dial" [minutes]="seconds / 60" />
        <span class="value">{{ short() }}</span>
        @if (stateText()) {
          <span class="state">{{ stateText() }}</span>
        }
      </a>
    } @else if (exhausted()) {
      <a
        class="timer"
        routerLink="/cierre"
        role="timer"
        aria-live="off"
        [attr.aria-label]="label()"
        data-testid="reading-timer"
      >
        <mb-sector-dial class="dial" [minutes]="0" />
        <span class="value">Completado</span>
      </a>
    }
    <p class="visually-hidden" aria-live="polite">{{ timer.announcement() }}</p>
  `,
  styles: `
    :host {
      display: contents;
    }
    .timer {
      display: inline-flex;
      align-items: center;
      gap: var(--sp-2);
      min-block-size: 44px;
      padding-inline: var(--sp-2);
      font-family: var(--font-sans);
      font-size: var(--fs-ui);
      font-variant-numeric: tabular-nums;
      color: var(--c-ink-2);
      text-decoration: none;
      white-space: nowrap;
    }
    .timer:hover .value {
      text-decoration: underline;
    }
    .dial {
      inline-size: 1.5rem;
    }
    .reading .value {
      color: var(--c-ink);
    }
    .state {
      color: var(--c-ink-3);
      font-size: var(--fs-meta);
    }
  `,
})
export class ReadingTimerBadge {
  protected readonly timer = inject(ReadingTimer);
  private readonly auth = inject(AuthService);
  private readonly api = inject(ReadingApi);

  protected readonly remaining = computed(() => {
    const value = this.timer.remainingSeconds();
    return value && value > 0 ? value : null;
  });
  protected readonly exhausted = computed(
    () => this.timer.state() === 'exhausted' || this.timer.remainingSeconds() === 0,
  );
  protected readonly short = computed(() => formatRemaining(this.remaining() ?? 0));
  protected readonly label = computed(() =>
    this.exhausted()
      ? 'Has completado tus diez minutos de hoy'
      : `${formatRemaining(this.remaining() ?? 0, true)} restantes hoy`,
  );
  protected readonly stateText = computed(() =>
    !this.timer.reading() && this.timer.state() === 'activeElsewhere' ? 'En otro lugar' : '',
  );

  constructor() {
    // Con sesión y sin dato todavía: se pide el estado una vez. Al cerrar sesión se olvida.
    effect(() => {
      if (!this.auth.isAuthenticated()) {
        this.timer.clear();
        return;
      }
      if (this.timer.server() === null) {
        this.api.status().then(
          (status) => this.timer.update(status),
          () => undefined,
        );
      }
    });
  }
}
