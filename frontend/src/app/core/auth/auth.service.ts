import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Injectable, PLATFORM_ID, computed, inject, signal } from '@angular/core';
import { isPlatformBrowser } from '@angular/common';
import { firstValueFrom } from 'rxjs';

import {
  AuthStatus,
  LoginStep,
  MfaChallengeResponse,
  RegisterRequest,
  SessionResponse,
  UserSummary,
} from './auth.models';

const CSRF = { 'X-CSRF': '1' } as const;
const REFRESH_LOCK = 'mb-auth-refresh';
const CHANNEL = 'mb-auth';
/** Se renueva el token un minuto antes de que caduque. */
const REFRESH_MARGIN_MS = 60_000;

interface Session {
  token: string;
  expiresAt: number;
  user: UserSummary;
  mfa: boolean;
}

/**
 * Sesión del lector. El access token vive solo en memoria (nunca en localStorage); el refresh token
 * es una cookie HttpOnly que el navegador envía solo a /api/v1/auth (docs/SECURITY.md §1).
 *
 * El refresh se hace de uno en uno: dentro de la pestaña (una sola promesa en curso) y entre
 * pestañas (Web Locks), para que dos pestañas no presenten a la vez el mismo token rotado.
 */
@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly http = inject(HttpClient);
  private readonly isBrowser = isPlatformBrowser(inject(PLATFORM_ID));
  private readonly session = signal<Session | null>(null);
  private readonly statusSignal = signal<AuthStatus>(this.isBrowser ? 'unknown' : 'anonymous');
  private refreshInFlight: Promise<boolean> | null = null;
  private refreshTimer: ReturnType<typeof setTimeout> | undefined;
  private readonly channel =
    this.isBrowser && 'BroadcastChannel' in globalThis ? new BroadcastChannel(CHANNEL) : null;
  private readySettled!: (status: AuthStatus) => void;
  private readonly ready = new Promise<AuthStatus>((resolve) => (this.readySettled = resolve));

  readonly status = this.statusSignal.asReadonly();
  readonly user = computed(() => this.session()?.user ?? null);
  /** La sesión actual superó la verificación en dos pasos. */
  readonly mfaVerified = computed(() => this.session()?.mfa ?? false);
  readonly isAuthenticated = computed(() => this.statusSignal() === 'authenticated');

  constructor() {
    if (!this.isBrowser) this.readySettled('anonymous');
    // Otra pestaña cerró la sesión o entró: esta se pone al día.
    this.channel?.addEventListener('message', (event: MessageEvent<string>) => {
      if (event.data === 'logout') this.clear();
      if (event.data === 'login' && !this.session()) void this.refresh();
    });
  }

  accessToken(): string | null {
    return this.session()?.token ?? null;
  }

  /** Estado actual, esperando si hace falta a que se resuelva el inicial (recuperación desde la cookie). */
  whenReady(): Promise<AuthStatus> {
    return this.ready.then(() => this.statusSignal());
  }

  /** Recupera la sesión al arrancar: sin cookie, el servidor responde 204 y seguimos como anónimos. */
  async restore(): Promise<void> {
    if (!this.isBrowser) return;
    await this.refresh();
  }

  /** Rota el refresh token y obtiene un access token nuevo. Devuelve si hay sesión. */
  refresh(): Promise<boolean> {
    this.refreshInFlight ??= this.withCrossTabLock(() => this.doRefresh()).finally(() => {
      this.refreshInFlight = null;
    });
    return this.refreshInFlight;
  }

  /**
   * Primer paso del acceso. Sin verificación en dos pasos, entra directamente; con ella, devuelve el reto que
   * hay que completar con {@link loginWithCode}.
   */
  async login(email: string, password: string): Promise<LoginStep> {
    const response = await firstValueFrom(
      this.http.post<SessionResponse | MfaChallengeResponse>('/api/v1/auth/login', {
        email,
        password,
      }),
    );
    if ('mfaRequired' in response && response.mfaRequired) {
      return { kind: 'mfa', challenge: response.challenge, expiresAt: response.expiresAt };
    }
    const session = response as SessionResponse;
    this.establish(session);
    this.channel?.postMessage('login');
    return { kind: 'session', user: session.user };
  }

  /** Segundo paso: código de la app de autenticación o código de recuperación. */
  async loginWithCode(challenge: string, code: string): Promise<UserSummary> {
    const response = await firstValueFrom(
      this.http.post<SessionResponse>('/api/v1/auth/login/mfa', { challenge, code }),
    );
    this.establish(response);
    this.channel?.postMessage('login');
    return response.user;
  }

  async logout(): Promise<void> {
    try {
      await firstValueFrom(this.http.post('/api/v1/auth/logout', null, { headers: CSRF }));
    } catch {
      // Aunque falle la red, la sesión local se cierra; el token del servidor caducará.
    } finally {
      this.clear();
      this.channel?.postMessage('logout');
    }
  }

  /** La cuenta ya no existe (borrado) o la contraseña cambió desde el enlace: solo limpiar. */
  forget(): void {
    this.clear();
    this.channel?.postMessage('logout');
  }

  register(request: RegisterRequest): Promise<unknown> {
    return firstValueFrom(this.http.post('/api/v1/auth/register', request));
  }

  verifyEmail(userId: string, token: string): Promise<unknown> {
    return firstValueFrom(this.http.post('/api/v1/auth/verify-email', { userId, token }));
  }

  resendVerification(email: string): Promise<unknown> {
    return firstValueFrom(this.http.post('/api/v1/auth/resend-verification', { email }));
  }

  forgotPassword(email: string): Promise<unknown> {
    return firstValueFrom(this.http.post('/api/v1/auth/forgot-password', { email }));
  }

  resetPassword(userId: string, token: string, newPassword: string): Promise<unknown> {
    return firstValueFrom(
      this.http.post('/api/v1/auth/reset-password', { userId, token, newPassword }),
    );
  }

  changePassword(currentPassword: string, newPassword: string): Promise<unknown> {
    return firstValueFrom(
      this.http.post(
        '/api/v1/auth/change-password',
        { currentPassword, newPassword },
        { headers: CSRF },
      ),
    );
  }

  private async doRefresh(): Promise<boolean> {
    try {
      const response = await firstValueFrom(
        this.http.post<SessionResponse | null>('/api/v1/auth/refresh', null, {
          headers: CSRF,
          observe: 'response',
        }),
      );
      if (response.status === 204 || !response.body?.accessToken) {
        this.clear();
        return false;
      }
      this.establish(response.body);
      return true;
    } catch (error) {
      // Sin conexión: si ya había sesión se conserva (el token aún puede valer); si no, anónimo.
      const offline = error instanceof HttpErrorResponse && error.status === 0;
      if (!(offline && this.session())) this.clear();
      return offline && this.session() !== null;
    }
  }

  private establish(response: SessionResponse): void {
    const expiresAt = Date.parse(response.accessTokenExpiresAt);
    this.session.set({
      token: response.accessToken,
      expiresAt,
      user: response.user,
      mfa: response.mfa === true,
    });
    this.settle('authenticated');
    this.schedule(expiresAt);
  }

  private clear(): void {
    clearTimeout(this.refreshTimer);
    this.session.set(null);
    this.settle('anonymous');
  }

  private settle(status: AuthStatus): void {
    this.statusSignal.set(status);
    this.readySettled(status);
  }

  private schedule(expiresAt: number): void {
    clearTimeout(this.refreshTimer);
    if (!this.isBrowser) return;
    const delay = Math.max(5_000, expiresAt - Date.now() - REFRESH_MARGIN_MS);
    this.refreshTimer = setTimeout(() => void this.refresh(), delay);
  }

  private withCrossTabLock<T>(work: () => Promise<T>): Promise<T> {
    const locks = this.isBrowser ? globalThis.navigator?.locks : undefined;
    return locks ? locks.request(REFRESH_LOCK, work) : work();
  }
}
