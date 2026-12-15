import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';

/**
 * Esfera de reloj con un sector resaltado: el motivo central de la marca.
 * `minutes` es la parte de la hora que se resalta (10 = el sexto de hora).
 * Se reutilizará como temporizador (M4) y en la pantalla de cierre.
 */
@Component({
  selector: 'mb-sector-dial',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: {
    '[attr.role]': "label() ? 'img' : null",
    '[attr.aria-label]': 'label() ?? null',
    '[attr.aria-hidden]': 'label() ? null : "true"',
  },
  template: `
    <svg viewBox="0 0 100 100">
      @for (tick of ticks; track tick.angle) {
        <line
          [attr.x1]="tick.x1"
          [attr.y1]="tick.y1"
          [attr.x2]="tick.x2"
          [attr.y2]="tick.y2"
          [class.major]="tick.major"
        />
      }
      <path class="sector" [attr.d]="sectorPath()" />
      <circle class="ring" cx="50" cy="50" r="44" />
      <circle class="hub" cx="50" cy="50" r="1.6" />
    </svg>
  `,
  styles: `
    :host {
      display: block;
      aspect-ratio: 1;
      color: var(--c-ink);
    }
    svg {
      display: block;
      inline-size: 100%;
      block-size: 100%;
      overflow: visible;
    }
    .ring {
      fill: none;
      stroke: currentColor;
      stroke-width: 1;
    }
    .sector {
      fill: var(--c-accent);
      transition: d var(--duration) ease-out;
    }
    .hub {
      fill: currentColor;
    }
    line {
      stroke: currentColor;
      stroke-width: 0.5;
      opacity: 0.45;
    }
    line.major {
      stroke-width: 1;
      opacity: 0.9;
    }
  `,
})
export class SectorDial {
  readonly minutes = input(10);
  readonly label = input<string>();

  protected readonly ticks = Array.from({ length: 60 }, (_, i) => {
    const angle = (i * 6 - 90) * (Math.PI / 180);
    const major = i % 5 === 0;
    const inner = major ? 37 : 40;
    const round = (v: number) => Math.round(v * 100) / 100;
    return {
      angle: i,
      major,
      x1: round(50 + inner * Math.cos(angle)),
      y1: round(50 + inner * Math.sin(angle)),
      x2: round(50 + 42 * Math.cos(angle)),
      y2: round(50 + 42 * Math.sin(angle)),
    };
  });

  protected readonly sectorPath = computed(() => sectorPath(this.minutes()));
}

/** Sector circular desde las 12 en sentido horario, de radio 44 centrado en (50, 50). */
export function sectorPath(minutes: number): string {
  const clamped = Math.min(60, Math.max(0, minutes));
  if (clamped === 0) return '';
  if (clamped === 60) return 'M50 6 A44 44 0 1 1 49.99 6 Z';
  const end = (clamped * 6 - 90) * (Math.PI / 180);
  const x = Math.round((50 + 44 * Math.cos(end)) * 100) / 100;
  const y = Math.round((50 + 44 * Math.sin(end)) * 100) / 100;
  const largeArc = clamped > 30 ? 1 : 0;
  return `M50 50 L50 6 A44 44 0 ${largeArc} 1 ${x} ${y} Z`;
}
