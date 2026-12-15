import { ChangeDetectionStrategy, Component, input } from '@angular/core';

/**
 * Logotipo tipográfico (SVG generado por tools/brand/build_brand.py) pintado con máscara CSS:
 * toma el color del texto (`currentColor`), así funciona en ambos temas sin duplicar archivos.
 */
@Component({
  selector: 'mb-wordmark',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: {
    role: 'img',
    'aria-label': 'MERIENEL BRIEF',
    '[class.compact]': "variant() === 'compact'",
  },
  template: '',
  styles: `
    :host {
      display: block;
      aspect-ratio: 410.34 / 79.95;
      background: currentColor;
      mask: url('/brand/wordmark.svg') center / contain no-repeat;
    }
    :host(.compact) {
      aspect-ratio: 223.92 / 25.02;
      mask-image: url('/brand/wordmark-compact.svg');
    }
  `,
})
export class Wordmark {
  readonly variant = input<'full' | 'compact'>('full');
}
