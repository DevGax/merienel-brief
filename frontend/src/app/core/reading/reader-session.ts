import { DOCUMENT } from '@angular/common';
import { DestroyRef, Injectable, inject, signal } from '@angular/core';
import { Router } from '@angular/router';

import { problemCode, problemOf } from '../api/problem';
import { ActivityMonitor } from './activity-monitor';
import { ReadingApi } from './reading-api';
import { ReadingTimer } from './reading-timer';
import { ReadingStatus } from './reading.models';

export type SessionPhase = 'opening' | 'reading' | 'paused' | 'elsewhere' | 'exhausted' | 'error';

/** Identificador aleatorio de esta pestaña; solo diagnóstico en el servidor, nunca se persiste. */
const CLIENT_INSTANCE_ID =
  typeof crypto !== 'undefined' && 'randomUUID' in crypto
    ? crypto.randomUUID()
    : Math.random().toString(36).slice(2);

/**
 * Sesión de lectura de un artículo (docs/ARCHITECTURE.md §6.3). Late cada `heartbeatIntervalSeconds`
 * solo mientras el lector está activo, pausa en cuanto deja de estarlo y late al volver. El estado
 * que muestra siempre es el que devuelve el servidor.
 */
@Injectable()
export class ReaderSession {
  private readonly api = inject(ReadingApi);
  private readonly timer = inject(ReadingTimer);
  private readonly activity = inject(ActivityMonitor);
  private readonly router = inject(Router);
  private readonly document = inject(DOCUMENT);

  private readonly phaseSignal = signal<SessionPhase>('opening');
  readonly phase = this.phaseSignal.asReadonly();

  private sessionId: string | null = null;
  private sequence = 0;
  private intervalMs = 15_000;
  private lastBeatAt = 0;
  private inFlight = false;
  private reachedEnd = false;
  private wasActive = false;
  private loop: ReturnType<typeof setInterval> | null = null;

  constructor() {
    const win = this.document.defaultView;
    const onPageHide = () => this.pauseOnUnload();
    win?.addEventListener('pagehide', onPageHide);
    inject(DestroyRef).onDestroy(() => {
      win?.removeEventListener('pagehide', onPageHide);
      this.stop();
    });
  }

  /** Abre la sesión de un artículo. Si había otra (navegación entre artículos), la pausa antes. */
  async start(articleId: string): Promise<void> {
    if (this.sessionId) {
      this.stop();
      this.sessionId = null;
      this.sequence = 0;
      this.reachedEnd = false;
    }
    this.phaseSignal.set('opening');
    try {
      const opened = await this.api.open(articleId, CLIENT_INSTANCE_ID);
      this.sessionId = opened.sessionId;
      this.intervalMs = opened.heartbeatIntervalSeconds * 1000;
      this.activity.setThreshold(opened.inactivityThresholdSeconds);
      this.lastBeatAt = Date.now();
      this.wasActive = this.activity.active();
      this.apply(opened.status);
      if (this.phaseSignal() === 'reading' && !this.wasActive) this.enterPause();
      this.loop = setInterval(() => void this.onTick(), 1000);
    } catch (error) {
      this.handleError(error);
    }
  }

  /** El lector llegó al final del artículo: se comunica en el próximo latido. */
  markReachedEnd(): void {
    this.reachedEnd = true;
  }

  /** «Leer aquí»: esta pestaña toma el relevo de la que estaba leyendo. */
  async takeOver(): Promise<void> {
    await this.beat(true);
  }

  private async onTick(): Promise<void> {
    this.activity.tick();
    const active = this.activity.active();
    const phase = this.phaseSignal();
    if (phase === 'exhausted' || phase === 'error' || !this.sessionId) return;

    if (!active) {
      if (this.wasActive && phase === 'reading') await this.pause();
      this.wasActive = false;
      return;
    }

    const resumed = !this.wasActive;
    this.wasActive = true;
    // Al volver se late enseguida (el servidor solo ancla el reloj); después, cada intervalo.
    if (resumed || Date.now() - this.lastBeatAt >= this.intervalMs) await this.beat(false);
  }

  private async beat(takeOver: boolean): Promise<void> {
    if (!this.sessionId || this.inFlight) return;
    this.inFlight = true;
    this.lastBeatAt = Date.now();
    try {
      const status = await this.api.heartbeat(
        this.sessionId,
        ++this.sequence,
        takeOver,
        this.reachedEnd,
      );
      this.reachedEnd = false;
      this.apply(status);
    } catch (error) {
      this.handleError(error);
    } finally {
      this.inFlight = false;
    }
  }

  private async pause(): Promise<void> {
    this.enterPause();
    if (!this.sessionId) return;
    try {
      const status = await this.api.pause(this.sessionId);
      this.timer.update(status);
      if (status.state === 'exhausted') this.exhaust();
    } catch {
      // Pausa de mejor esfuerzo: si se pierde, el servidor deja de cobrar al no recibir latidos.
    }
  }

  private enterPause(): void {
    this.timer.setReading(false);
    if (this.phaseSignal() === 'reading') this.phaseSignal.set('paused');
  }

  private apply(status: ReadingStatus): void {
    this.timer.update(status);
    switch (status.state) {
      case 'active':
        this.phaseSignal.set('reading');
        this.timer.setReading(true);
        break;
      case 'activeElsewhere':
        this.phaseSignal.set('elsewhere');
        this.timer.setReading(false);
        break;
      case 'exhausted':
        this.exhaust();
        break;
      default:
        this.phaseSignal.set('paused');
        this.timer.setReading(false);
    }
  }

  private exhaust(): void {
    this.phaseSignal.set('exhausted');
    this.timer.setReading(false);
    this.clearLoop();
    void this.router.navigateByUrl('/cierre');
  }

  private handleError(error: unknown): void {
    const problem = problemOf(error);
    if (problemCode(problem) === 'daily-limit-reached') {
      this.exhaust();
      return;
    }
    // Un fallo de red puntual no detiene la lectura: el siguiente latido lo reintenta con otra secuencia.
    if (problem?.status === 0 || (problem?.status ?? 500) >= 500) return;
    this.phaseSignal.set('error');
    this.timer.setReading(false);
    this.clearLoop();
  }

  private pauseOnUnload(): void {
    if (this.sessionId && this.phaseSignal() === 'reading') this.api.pauseOnUnload(this.sessionId);
  }

  private stop(): void {
    this.clearLoop();
    this.pauseOnUnload();
    this.timer.setReading(false);
  }

  private clearLoop(): void {
    if (this.loop !== null) clearInterval(this.loop);
    this.loop = null;
  }
}
