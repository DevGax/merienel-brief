import { ChangeDetectionStrategy, Component } from '@angular/core';
import { RouterLink } from '@angular/router';

@Component({
  selector: 'mb-not-found',
  imports: [RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <article aria-labelledby="nf-title">
      <p class="kicker">Página no encontrada</p>
      <h1 id="nf-title">Esta página no está en ninguna edición</h1>
      <p class="deck">Puede que el enlace sea antiguo o que se haya escrito mal.</p>
      <p><a routerLink="/">Volver a la portada</a></p>
    </article>
  `,
  styleUrl: '../../shared/ui/prose.css',
})
export class NotFound {}
