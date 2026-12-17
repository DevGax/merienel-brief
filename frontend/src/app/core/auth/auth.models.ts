export interface UserSummary {
  id: string;
  email: string;
  displayName: string | null;
  roles: string[];
  /** La cuenta tiene activada la verificación en dos pasos. */
  mfaEnabled: boolean;
}

export interface SessionResponse {
  accessToken: string;
  accessTokenExpiresAt: string;
  user: UserSummary;
  /** La sesión superó el segundo factor (la mesa lo exige, ADR-035). */
  mfa: boolean;
}

/** Respuesta de /auth/login cuando la cuenta tiene segundo factor: aún no hay sesión. */
export interface MfaChallengeResponse {
  mfaRequired: true;
  challenge: string;
  expiresAt: string;
}

/** Resultado del primer paso del acceso. */
export type LoginStep =
  { kind: 'session'; user: UserSummary } | { kind: 'mfa'; challenge: string; expiresAt: string };

export interface MfaStatus {
  enabled: boolean;
  required: boolean;
  recoveryCodesLeft: number;
}

export interface MfaSetup {
  sharedKey: string;
  authenticatorUri: string;
}

/** Roles de la mesa de redacción: exigen verificación en dos pasos. */
export const DESK_ROLES = ['Editor', 'Admin'] as const;

export type AuthStatus = 'unknown' | 'anonymous' | 'authenticated';

export interface RegisterRequest {
  email: string;
  password: string;
  displayName: string | null;
  timeZone: string;
}
