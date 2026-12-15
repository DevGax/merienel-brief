import { HttpClient, HttpResponse } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';

import { Preferences, Profile } from './account.models';

@Injectable({ providedIn: 'root' })
export class AccountService {
  private readonly http = inject(HttpClient);

  profile(): Promise<Profile> {
    return firstValueFrom(this.http.get<Profile>('/api/v1/me'));
  }

  updateProfile(changes: {
    displayName?: string | null;
    timeZone?: string | null;
  }): Promise<Profile> {
    return firstValueFrom(this.http.patch<Profile>('/api/v1/me', changes));
  }

  preferences(): Promise<Preferences> {
    return firstValueFrom(this.http.get<Preferences>('/api/v1/me/preferences'));
  }

  updatePreferences(preferences: Preferences): Promise<Preferences> {
    return firstValueFrom(this.http.put<Preferences>('/api/v1/me/preferences', preferences));
  }

  exportData(): Promise<HttpResponse<Blob>> {
    return firstValueFrom(
      this.http.get('/api/v1/me/export', { observe: 'response', responseType: 'blob' }),
    );
  }

  deleteAccount(password: string): Promise<unknown> {
    return firstValueFrom(this.http.request('DELETE', '/api/v1/me', { body: { password } }));
  }
}
