import { ChangeDetectionStrategy, Component } from '@angular/core';

/** Monograma: M serif dentro de una esfera con el sector de 60° («el sexto de hora»). Decorativo. */
@Component({
  selector: 'mb-monogram',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { 'aria-hidden': 'true' },
  template: '<span class="sector"></span><span class="mark"></span>',
  styles: `
    :host {
      display: inline-grid;
      aspect-ratio: 1;
      inline-size: 2.5rem;
    }
    span {
      grid-area: 1 / 1;
    }
    /* Sector de 60° (de las 12 a las 2) con el acento del tema; encima, esfera y M con el color del texto. */
    .sector {
      background: conic-gradient(var(--c-accent) 0deg 60deg, transparent 60deg);
      mask: radial-gradient(circle, #000 0 44%, transparent 44%);
    }
    .mark {
      background: currentColor;
      mask: url('/brand/monogram-mark.svg') center / contain no-repeat;
    }
  `,
})
export class Monogram {}
