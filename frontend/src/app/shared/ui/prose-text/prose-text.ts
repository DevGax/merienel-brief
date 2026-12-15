import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';

import { inlineSegments, paragraphs } from './restricted-markdown';

/** Pinta Markdown restringido como párrafos (ver `restricted-markdown.ts`). */
@Component({
  selector: 'mb-prose-text',
  changeDetection: ChangeDetectionStrategy.OnPush,
  // El texto suelto va en <ng-container>: así los saltos de línea de la plantilla quedan en nodos
  // solo de espacios, que Angular elimina, y no dentro del párrafo («matiz .»).
  template: `@for (paragraph of blocks(); track $index) {
    <p>
      @for (s of paragraph; track $index) {
        @if (s.strong) {
          <strong>{{ s.text }}</strong>
        } @else if (s.em) {
          <em>{{ s.text }}</em>
        } @else {
          <ng-container>{{ s.text }}</ng-container>
        }
      }
    </p>
  }`,
  styles: `
    :host {
      display: contents;
    }
  `,
})
export class ProseText {
  readonly markdown = input.required<string>();

  protected readonly blocks = computed(() => paragraphs(this.markdown()).map(inlineSegments));
}
