export interface UserSummary {
  id: string;
  email: string;
  displayName: string | null;
  roles: string[];
}

export interface SessionResponse {
  accessToken: string;
  accessTokenExpiresAt: string;
  user: UserSummary;
}

export type AuthStatus = 'unknown' | 'anonymous' | 'authenticated';

export interface RegisterRequest {
  email: string;
  password: string;
  displayName: string | null;
  timeZone: string;
}
