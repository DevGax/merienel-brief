import { DOCUMENT } from '@angular/common';
import { Injectable, effect, inject } from '@angular/core';

import { AuthService } from '../auth/auth.service';
import { ThemeService } from '../theme/theme.service';
import { Preferences } from './account.models';
import { AccountService } from './account.service';

/**
 * Aplica las preferencias de lectura guardadas en la cuenta: tema, tamaño de letra y movimiento
 * reducido. Solo afectan a la presentación; al cerrar sesión se vuelve a los valores por defecto.
 */
@Injectable({ providedIn: 'root' })
export class ReadingPreferences {
  private readonly document = inject(DOCUMENT);
  private readonly theme = inject(ThemeService);
  private readonly account = inject(AccountService);
  private readonly auth = inject(AuthService);

  constructor() {
    effect(() => {
      if (this.auth.isAuthenticated()) {
        this.account.preferences().then(
          (p) => this.apply(p),
          () => undefined, // Sin preferencias no se bloquea nada: se queda la presentación por defecto.
        );
      } else if (this.auth.status() === 'anonymous') {
        this.reset();
      }
    });
  }

  apply(preferences: Preferences): void {
    this.theme.set(preferences.theme);
    const root = this.document.documentElement;
    if (preferences.fontScalePercent === 100) root.style.removeProperty('font-size');
    else root.style.fontSize = `${preferences.fontScalePercent}%`;
    root.toggleAttribute('data-reduced-motion', preferences.reducedMotion);
  }

  private reset(): void {
    const root = this.document.documentElement;
    root.style.removeProperty('font-size');
    root.removeAttribute('data-reduced-motion');
  }
}
