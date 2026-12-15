import { ChangeDetectionStrategy, Component, input } from '@angular/core';

/** Mancheta tipográfica provisional. El logotipo SVG definitivo llega en M2. */
@Component({
  selector: 'mb-masthead',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <header class="masthead">
      <p class="name">Merienel</p>
      <p class="brief"><span>Brief</span></p>
      @if (tagline()) {
        <p class="tagline">{{ tagline() }}</p>
      }
    </header>
  `,
  styles: `
    .masthead {
      text-align: center;
      padding-block: var(--sp-7) var(--sp-5);
      border-bottom: var(--rule-strong);
    }
    .name {
      margin: 0;
      font-family: var(--font-serif);
      font-size: var(--fs-display);
      font-weight: 500;
      font-variant-caps: all-small-caps;
      letter-spacing: 0.08em;
      line-height: 1;
    }
    .brief {
      display: flex;
      align-items: center;
      gap: var(--sp-4);
      margin: var(--sp-3) auto 0;
      max-width: 28rem;
    }
    .brief::before,
    .brief::after {
      content: '';
      flex: 1;
      border-top: var(--rule-thin);
      border-color: var(--c-ink-3);
    }
    .brief span {
      font-family: var(--font-sans);
      font-size: var(--fs-meta);
      font-weight: 600;
      letter-spacing: 0.32em;
      text-transform: uppercase;
      color: var(--c-ink-2);
    }
    .tagline {
      margin: var(--sp-4) 0 0;
      font-style: italic;
      color: var(--c-ink-2);
    }
  `,
})
export class Masthead {
  readonly tagline = input<string>();
}
