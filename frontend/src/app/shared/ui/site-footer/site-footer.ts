import { ChangeDetectionStrategy, Component } from '@angular/core';
import { RouterLink } from '@angular/router';

import { Monogram } from '../monogram/monogram';

@Component({
  selector: 'mb-site-footer',
  imports: [RouterLink, Monogram],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <footer class="footer">
      <div class="sign">
        <mb-monogram />
        <p>Diez minutos al día.<br />Un mundo más por descubrir.</p>
      </div>
      <nav aria-label="Información legal">
        <a routerLink="/concepto">El concepto</a>
        <a routerLink="/privacidad">Privacidad</a>
        <a routerLink="/terminos">Términos de uso</a>
        <a href="/fonts/licenses/newsreader/LICENSE">Licencias tipográficas</a>
      </nav>
      <p class="colophon">© {{ year }} MERIENEL BRIEF · Compuesto en Newsreader e Inter.</p>
    </footer>
  `,
  styles: `
    .footer {
      display: grid;
      gap: var(--sp-5);
      inline-size: min(100% - 2 * var(--gutter), var(--container) - 2 * var(--gutter));
      margin-inline: auto;
      padding-block: var(--sp-7) var(--sp-6);
      border-top: var(--rule-strong);
      font-family: var(--font-sans);
      font-size: var(--fs-ui);
      color: var(--c-ink-2);
    }
    .sign {
      display: flex;
      align-items: center;
      gap: var(--sp-4);
    }
    .sign p {
      margin: 0;
      font-family: var(--font-serif);
      font-style: italic;
      font-size: var(--fs-body);
      color: var(--c-ink);
    }
    nav {
      display: flex;
      flex-wrap: wrap;
      gap: var(--sp-2) var(--sp-5);
    }
    nav a {
      color: var(--c-ink-2);
    }
    .colophon {
      margin: 0;
      font-size: var(--fs-meta);
      color: var(--c-ink-3);
    }
  `,
})
export class SiteFooter {
  protected readonly year = new Date().getFullYear();
}
