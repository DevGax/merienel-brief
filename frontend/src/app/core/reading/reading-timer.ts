import { Injectable, computed, signal } from '@angular/core';

import { ReadingStatus } from './reading.models';

/** Margen máximo de interpolación local sobre el último dato del servidor. */
const MAX_INTERPOLATION_SECONDS = 20;

/**
 * Tiempo restante del día, compartido por la cabecera y las páginas de lectura. El servidor es la
 * autoridad: el valor local solo interpola entre latidos mientras esta pestaña lee y se corrige con
 * cada respuesta. Nada de esto se guarda en el navegador.
 */
@Injectable({ providedIn: 'root' })
export class ReadingTimer {
  private readonly status = signal<ReadingStatus | null>(null);
  private readonly anchor = signal(0);
  private readonly now = signal(0);
  private readonly ticking = signal(false);
  private interval: ReturnType<typeof setInterval> | null = null;

  /** Estado del servidor tal como llegó por última vez. */
  readonly server = this.status.asReadonly();

  /** Estado de lectura visto por esta pestaña. */
  readonly state = computed(() => this.status()?.state ?? null);
  readonly reading = this.ticking.asReadonly();

  readonly remainingSeconds = computed(() => {
    const status = this.status();
    if (!status) return null;
    if (!this.ticking()) return status.remainingSeconds;
    const elapsed = Math.min(
      MAX_INTERPOLATION_SECONDS,
      Math.max(0, Math.floor((this.now() - this.anchor()) / 1000)),
    );
    return Math.max(0, status.remainingSeconds - elapsed);
  });

  /** Anuncio accesible: solo a los 5 min, a 1 min y al agotar (docs/UX_UI.md §4.4). */
  readonly announcement = computed(() => {
    const remaining = this.remainingSeconds();
    if (remaining === null) return '';
    if (remaining === 0) return 'Has completado tus diez minutos de hoy.';
    if (remaining <= 60) return 'Queda un minuto de lectura.';
    if (remaining <= 300) return 'Quedan cinco minutos de lectura.';
    return '';
  });

  update(status: ReadingStatus): void {
    this.status.set(status);
    const now = Date.now();
    this.anchor.set(now);
    this.now.set(now);
  }

  /** Esta pestaña empieza o deja de consumir tiempo. */
  setReading(reading: boolean): void {
    if (reading === this.ticking()) return;
    if (!reading) {
      // Al parar, el valor mostrado se congela donde estaba hasta la próxima respuesta del servidor.
      const status = this.status();
      const remaining = this.remainingSeconds();
      if (status && remaining !== null) this.status.set({ ...status, remainingSeconds: remaining });
      if (this.interval !== null) clearInterval(this.interval);
      this.interval = null;
      this.ticking.set(false);
      return;
    }
    const now = Date.now();
    this.anchor.set(now);
    this.now.set(now);
    this.ticking.set(true);
    this.interval = setInterval(() => this.now.set(Date.now()), 1000);
  }

  clear(): void {
    this.setReading(false);
    this.status.set(null);
  }
}

/** «7 min» para la cabecera; «7 min 12 s» para el texto completo. */
export function formatRemaining(seconds: number, precise = false): string {
  const minutes = Math.floor(seconds / 60);
  const rest = seconds % 60;
  if (!precise) return seconds > 0 && seconds < 60 ? '<1 min' : `${Math.ceil(seconds / 60)} min`;
  if (minutes === 0) return `${rest} s`;
  return rest === 0 ? `${minutes} min` : `${minutes} min ${rest} s`;
}
