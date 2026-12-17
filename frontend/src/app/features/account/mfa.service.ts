import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';

import { MfaSetup, MfaStatus } from '../../core/auth/auth.models';
import { AuthService } from '../../core/auth/auth.service';

const CSRF = { 'X-CSRF': '1' } as const;

/**
 * Gestión de la verificación en dos pasos de la propia cuenta (ADR-035). Vive en el chunk del perfil: la carga
 * inicial solo necesita el segundo paso del acceso, que está en AuthService.
 */
@Injectable({ providedIn: 'root' })
export class MfaService {
  private readonly http = inject(HttpClient);
  private readonly auth = inject(AuthService);

  status(): Promise<MfaStatus> {
    return firstValueFrom(this.http.get<MfaStatus>('/api/v1/auth/mfa'));
  }

  setup(): Promise<MfaSetup> {
    return firstValueFrom(
      this.http.post<MfaSetup>('/api/v1/auth/mfa/setup', null, { headers: CSRF }),
    );
  }

  /** Activa la verificación y renueva el token para que la sesión cuente como verificada. */
  async enable(code: string): Promise<string[]> {
    const response = await firstValueFrom(
      this.http.post<{ recoveryCodes: string[] }>(
        '/api/v1/auth/mfa/enable',
        { code },
        { headers: CSRF },
      ),
    );
    await this.auth.refresh();
    return response.recoveryCodes;
  }

  async disable(password: string, code: string): Promise<void> {
    await firstValueFrom(
      this.http.post('/api/v1/auth/mfa/disable', { password, code }, { headers: CSRF }),
    );
    await this.auth.refresh();
  }

  async regenerateRecoveryCodes(code: string): Promise<string[]> {
    const response = await firstValueFrom(
      this.http.post<{ recoveryCodes: string[] }>(
        '/api/v1/auth/mfa/recovery-codes',
        { code },
        { headers: CSRF },
      ),
    );
    return response.recoveryCodes;
  }
}
