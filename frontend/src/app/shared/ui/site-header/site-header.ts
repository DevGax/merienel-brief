import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { RouterLink, RouterLinkActive } from '@angular/router';

import { AuthService } from '../../../core/auth/auth.service';
import { ReadingTimerBadge } from '../reading-timer/reading-timer';
import { ThemeToggle } from '../theme-toggle/theme-toggle';
import { Wordmark } from '../wordmark/wordmark';

@Component({
  selector: 'mb-site-header',
  imports: [RouterLink, RouterLinkActive, ReadingTimerBadge, ThemeToggle, Wordmark],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <a class="skip-link" href="#contenido">Saltar al contenido</a>
    <header class="bar">
      <a routerLink="/" class="home" aria-label="MERIENEL BRIEF, inicio">
        <mb-wordmark variant="compact" />
      </a>
      @if (auth.isAuthenticated()) {
        <mb-reading-timer />
      }
      <nav aria-label="Principal">
        @if (auth.isAuthenticated()) {
          <a routerLink="/hoy" routerLinkActive="active" ariaCurrentWhenActive="page">Hoy</a>
          <a routerLink="/archivo" routerLinkActive="active" ariaCurrentWhenActive="page"
            >Archivo</a
          >
          <a routerLink="/buscar" routerLinkActive="active" ariaCurrentWhenActive="page">Buscar</a>
          <a routerLink="/biblioteca" routerLinkActive="active" ariaCurrentWhenActive="page"
            >Biblioteca</a
          >
          <a routerLink="/perfil" routerLinkActive="active" ariaCurrentWhenActive="page"
            >Tu cuenta</a
          >
          @if (isEditor()) {
            <a routerLink="/admin" routerLinkActive="active" ariaCurrentWhenActive="page"
              >Redacción</a
            >
          }
        } @else {
          <a routerLink="/concepto" routerLinkActive="active" ariaCurrentWhenActive="page"
            >El concepto</a
          >
          <a routerLink="/entrar" routerLinkActive="active" ariaCurrentWhenActive="page">Entrar</a>
        }
        <mb-theme-toggle />
      </nav>
    </header>
  `,
  styles: `
    .bar {
      display: flex;
      align-items: center;
      justify-content: space-between;
      gap: var(--sp-4);
      inline-size: min(100% - 2 * var(--gutter), var(--container) - 2 * var(--gutter));
      margin-inline: auto;
      padding-block: var(--sp-3);
      border-bottom: var(--rule-thin);
    }
    .home {
      margin-inline-end: auto;
      color: var(--c-ink);
      inline-size: clamp(8.5rem, 30vw, 12rem);
      flex-shrink: 0;
      padding-block: var(--sp-2);
    }
    nav {
      display: flex;
      align-items: center;
      gap: var(--sp-3);
      font-family: var(--font-sans);
      font-size: var(--fs-ui);
    }
    nav a {
      white-space: nowrap;
      color: var(--c-ink-2);
      text-decoration: none;
      padding: var(--sp-2);
    }
    nav a:hover,
    nav a.active {
      color: var(--c-ink);
      text-decoration: underline;
      text-decoration-thickness: 1px;
    }
    /* Hasta tableta horizontal la navegación (hasta seis enlaces con la mesa) baja a su propia fila
       bajo la cabecera, sin encoger objetivos táctiles. */
    @media (max-width: 64rem) {
      .bar {
        flex-wrap: wrap;
        row-gap: 0;
      }
      nav {
        flex-wrap: wrap;
        column-gap: var(--sp-1);
        inline-size: 100%;
        margin-inline-start: calc(-1 * var(--sp-2));
      }
      nav mb-theme-toggle {
        margin-inline-start: auto;
      }
    }
    .skip-link {
      position: absolute;
      inset-inline-start: var(--sp-4);
      inset-block-start: -4rem;
      z-index: 10;
      padding: var(--sp-2) var(--sp-4);
      background: var(--c-ink);
      color: var(--c-paper);
      font-family: var(--font-sans);
    }
    .skip-link:focus {
      inset-block-start: var(--sp-2);
    }
  `,
})
export class SiteHeader {
  protected readonly auth = inject(AuthService);
  protected readonly isEditor = computed(() =>
    (this.auth.user()?.roles ?? []).some((r) => r === 'Editor' || r === 'Admin'),
  );
}
