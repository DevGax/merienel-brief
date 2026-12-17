import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';

import { AuthService } from '../../core/auth/auth.service';
import { problemMessage, problemOf } from '../../core/api/problem';
import { AdminApi } from './admin-api';
import { AdminUser, Role, dateTime } from './admin.models';

const ROLES: Role[] = ['Reader', 'Editor', 'Admin'];
const ROLE_LABELS: Record<Role, string> = { Reader: 'Lector', Editor: 'Editor', Admin: 'Admin' };

/**
 * Usuarios: búsqueda por correo, rol, bloqueo (con motivo) y restablecimiento de la verificación en dos pasos.
 * Nadie se modifica a sí mismo.
 */
@Component({
  selector: 'mb-admin-users',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <h1>Usuarios</h1>
    <form class="toolbar" role="search" (submit)="$event.preventDefault(); search(q.value)">
      <div class="field">
        <label for="user-query">Correo</label>
        <input id="user-query" #q type="search" autocomplete="off" />
      </div>
      <button type="submit" class="button secondary small">Buscar</button>
    </form>
    <p class="form-status" [class.is-error]="isError()" role="status">{{ message() }}</p>
    @if (failed()) {
      <p role="alert">No se han podido cargar los usuarios.</p>
    } @else {
      <div class="table-scroll" role="region" aria-label="Tabla de usuarios" tabindex="0">
        <table class="desk-table">
          <thead>
            <tr>
              <th scope="col">Correo</th>
              <th scope="col">Rol</th>
              <th scope="col">Estado</th>
              <th scope="col">Alta</th>
              <th scope="col">Último acceso</th>
              <th scope="col">Acciones</th>
            </tr>
          </thead>
          <tbody>
            @for (u of items(); track u.id) {
              <tr>
                <td>
                  {{ u.email }}
                  @if (u.displayName) {
                    <span class="meta">· {{ u.displayName }}</span>
                  }
                </td>
                <td>
                  @if (isSelf(u)) {
                    {{ roleLabels[u.role] }} <span class="meta">(tú)</span>
                  } @else {
                    <label class="visually-hidden" [for]="'role-' + u.id"
                      >Rol de {{ u.email }}</label
                    >
                    <select
                      [id]="'role-' + u.id"
                      [value]="u.role"
                      [disabled]="busy()"
                      (change)="setRole(u, $any($event.target).value)"
                    >
                      @for (r of roles; track r) {
                        <option [value]="r">{{ roleLabels[r] }}</option>
                      }
                    </select>
                  }
                </td>
                <td>
                  @if (u.blocked) {
                    <span class="pill is-bad">Bloqueado</span>
                    <span class="meta">{{ u.blockedReason }}</span>
                  } @else if (!u.emailConfirmed) {
                    <span class="pill is-warn">Sin confirmar</span>
                  } @else {
                    <span class="pill is-good">Activo</span>
                  }
                  @if (u.mfaEnabled) {
                    <span class="meta">· Dos pasos</span>
                  } @else if (u.role !== 'Reader') {
                    <span class="meta">· Sin dos pasos: no puede usar la mesa</span>
                  }
                </td>
                <td>{{ when(u.createdAt) }}</td>
                <td>{{ when(u.lastLoginAt) }}</td>
                <td>
                  @if (!isSelf(u)) {
                    @if (u.blocked) {
                      <button
                        type="button"
                        class="link-button"
                        [disabled]="busy()"
                        (click)="unblock(u)"
                      >
                        Desbloquear
                      </button>
                    } @else {
                      <button
                        type="button"
                        class="link-button"
                        [disabled]="busy()"
                        (click)="block(u)"
                      >
                        Bloquear
                      </button>
                    }
                    @if (u.mfaEnabled) {
                      <button
                        type="button"
                        class="link-button"
                        [disabled]="busy()"
                        (click)="resetMfa(u)"
                      >
                        Restablecer dos pasos
                      </button>
                    }
                  }
                </td>
              </tr>
            } @empty {
              <tr>
                <td colspan="6">Sin resultados.</td>
              </tr>
            }
          </tbody>
        </table>
      </div>
      @if (nextCursor()) {
        <p class="more">
          <button type="button" class="button secondary small" (click)="load(true)">
            Cargar más
          </button>
        </p>
      }
    }
  `,
})
export class UsersPage {
  private readonly api = inject(AdminApi);
  private readonly auth = inject(AuthService);
  protected readonly roles = ROLES;
  protected readonly roleLabels = ROLE_LABELS;
  protected readonly when = dateTime;
  protected readonly items = signal<AdminUser[]>([]);
  protected readonly nextCursor = signal<string | null>(null);
  protected readonly failed = signal(false);
  protected readonly busy = signal(false);
  protected readonly message = signal('');
  protected readonly isError = signal(false);
  private query = '';

  constructor() {
    void this.load(false);
  }

  protected isSelf(u: AdminUser): boolean {
    return u.id === this.auth.user()?.id;
  }

  protected search(query: string): void {
    this.query = query.trim();
    void this.load(false);
  }

  protected async load(more: boolean): Promise<void> {
    try {
      const page = await this.api.users(this.query, more ? this.nextCursor() : null);
      this.items.set(more ? [...this.items(), ...page.items] : page.items);
      this.nextCursor.set(page.nextCursor);
    } catch {
      this.failed.set(true);
    }
  }

  protected setRole(u: AdminUser, role: Role): Promise<void> {
    return this.act(
      () => this.api.setRole(u.id, role),
      `${u.email} ahora es ${ROLE_LABELS[role]}.`,
    );
  }

  protected block(u: AdminUser): Promise<void> {
    const reason = globalThis.prompt?.(`Motivo del bloqueo de ${u.email}:`)?.trim();
    if (!reason) return Promise.resolve();
    return this.act(
      () => this.api.block(u.id, reason),
      `${u.email} bloqueado. Sus sesiones se han cerrado.`,
    );
  }

  protected resetMfa(u: AdminUser): Promise<void> {
    const sure = globalThis.confirm?.(
      `¿Quitar la verificación en dos pasos de ${u.email}? Se cerrarán sus sesiones y tendrá que configurarla de nuevo.`,
    );
    if (!sure) return Promise.resolve();
    return this.act(
      () => this.api.resetMfa(u.id),
      `Verificación en dos pasos de ${u.email} restablecida. Sus sesiones se han cerrado.`,
    );
  }

  protected unblock(u: AdminUser): Promise<void> {
    return this.act(() => this.api.unblock(u.id), `${u.email} desbloqueado.`);
  }

  private async act(action: () => Promise<AdminUser>, done: string): Promise<void> {
    this.busy.set(true);
    try {
      const updated = await action();
      this.items.set(this.items().map((u) => (u.id === updated.id ? updated : u)));
      this.isError.set(false);
      this.message.set(done);
    } catch (error) {
      this.isError.set(true);
      this.message.set(problemMessage(problemOf(error), 'No se ha podido completar la acción.'));
      void this.load(false);
    } finally {
      this.busy.set(false);
    }
  }
}
