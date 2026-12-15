import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';

import { ThemePreference, ThemeService } from '../../../core/theme/theme.service';

const LABELS: Record<ThemePreference, string> = {
  system: 'Tema: automático',
  light: 'Tema: claro',
  dark: 'Tema: oscuro',
};

@Component({
  selector: 'mb-theme-toggle',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <button
      type="button"
      (click)="theme.cycle()"
      [attr.aria-label]="label() + '. Pulsa para cambiar.'"
      [title]="label()"
    >
      <svg viewBox="0 0 24 24" aria-hidden="true">
        @switch (theme.preference()) {
          @case ('light') {
            <circle cx="12" cy="12" r="4" />
            <path
              d="M12 2.5v2M12 19.5v2M2.5 12h2M19.5 12h2M5.3 5.3l1.4 1.4M17.3 17.3l1.4 1.4M5.3 18.7l1.4-1.4M17.3 6.7l1.4-1.4"
            />
          }
          @case ('dark') {
            <path d="M20 14.5A8 8 0 1 1 9.5 4a6.5 6.5 0 0 0 10.5 10.5Z" />
          }
          @default {
            <circle cx="12" cy="12" r="8.5" />
            <path d="M12 3.5v17A8.5 8.5 0 0 0 12 3.5Z" class="fill" />
          }
        }
      </svg>
    </button>
  `,
  styles: `
    button {
      display: inline-grid;
      place-items: center;
      inline-size: 2.75rem;
      block-size: 2.75rem;
      padding: 0;
      border: 0;
      background: none;
      color: inherit;
      cursor: pointer;
      border-radius: 50%;
    }
    button:hover {
      background: color-mix(in srgb, currentColor 8%, transparent);
    }
    svg {
      inline-size: 1.25rem;
      block-size: 1.25rem;
      fill: none;
      stroke: currentColor;
      stroke-width: 1.5;
      stroke-linecap: round;
      stroke-linejoin: round;
    }
    .fill {
      fill: currentColor;
      stroke: none;
    }
  `,
})
export class ThemeToggle {
  protected readonly theme = inject(ThemeService);
  protected readonly label = computed(() => LABELS[this.theme.preference()]);
}
