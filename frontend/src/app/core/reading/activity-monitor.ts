import { DOCUMENT } from '@angular/common';
import { DestroyRef, Injectable, computed, inject, signal } from '@angular/core';

/** Eventos que cuentan como interacción del lector. */
const INTERACTION_EVENTS = [
  'pointerdown',
  'pointermove',
  'keydown',
  'wheel',
  'scroll',
  'touchstart',
] as const;

/**
 * Detecta si el lector está leyendo de verdad (docs/ARCHITECTURE.md §6.3): pestaña visible, ventana con
 * foco e interacción en los últimos `thresholdSeconds`. Solo decide cuándo latir; el servidor decide
 * cuánto cobrar. Se crea por página de artículo (no es global).
 */
@Injectable()
export class ActivityMonitor {
  private readonly document = inject(DOCUMENT);
  private readonly window = this.document.defaultView;

  private readonly visible = signal(true);
  private readonly focused = signal(true);
  private readonly lastInteraction = signal(Date.now());
  private readonly now = signal(Date.now());
  private thresholdMs = 60_000;

  /** Activo: visible, con foco y con interacción reciente. */
  readonly active = computed(
    () =>
      this.visible() && this.focused() && this.now() - this.lastInteraction() < this.thresholdMs,
  );

  constructor() {
    const win = this.window;
    if (!win) return;
    const onVisibility = () => {
      this.visible.set(this.document.visibilityState === 'visible');
      this.touch();
    };
    const onFocus = () => {
      this.focused.set(true);
      this.touch();
    };
    const onBlur = () => this.focused.set(false);
    const onInteraction = () => this.touch();

    this.visible.set(this.document.visibilityState === 'visible');
    this.focused.set(this.document.hasFocus());
    this.document.addEventListener('visibilitychange', onVisibility);
    win.addEventListener('focus', onFocus);
    win.addEventListener('blur', onBlur);
    for (const type of INTERACTION_EVENTS) {
      win.addEventListener(type, onInteraction, { passive: true, capture: true });
    }

    inject(DestroyRef).onDestroy(() => {
      this.document.removeEventListener('visibilitychange', onVisibility);
      win.removeEventListener('focus', onFocus);
      win.removeEventListener('blur', onBlur);
      for (const type of INTERACTION_EVENTS) {
        win.removeEventListener(type, onInteraction, { capture: true });
      }
    });
  }

  setThreshold(seconds: number): void {
    this.thresholdMs = seconds * 1000;
  }

  /** Avanza el reloj interno; lo llama el bucle de la sesión cada segundo. */
  tick(): void {
    this.now.set(Date.now());
  }

  private touch(): void {
    const now = Date.now();
    this.lastInteraction.set(now);
    this.now.set(now);
  }
}
