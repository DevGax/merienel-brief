import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';

/** Cintillo de categoría: etiqueta en versalitas con el acento (desaturado) de la categoría. */
@Component({
  selector: 'mb-category-kicker',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { '[style.--kicker-color]': 'color()' },
  template: '<span>{{ name() }}</span>',
  styles: `
    :host {
      display: inline-flex;
      align-items: center;
      gap: var(--sp-2);
      font-family: var(--font-sans);
      font-size: var(--fs-meta);
      font-weight: 600;
      letter-spacing: 0.08em;
      text-transform: uppercase;
      color: var(--kicker-color, var(--c-accent));
    }
    :host::before {
      content: '';
      inline-size: 1.5rem;
      border-top: 2px solid currentColor;
    }
  `,
})
export class CategoryKicker {
  readonly name = input.required<string>();
  /** Token de acento tal como lo da la API (`accentToken`, p. ej. `cat-historia`). */
  readonly accent = input<string>();

  protected readonly color = computed(() => {
    const token = this.accent();
    // Solo tokens de categoría bien formados: el valor acaba en un atributo style.
    return token && /^cat-[a-z0-9-]+$/.test(token) ? `var(--${token}, var(--c-accent))` : null;
  });
}
