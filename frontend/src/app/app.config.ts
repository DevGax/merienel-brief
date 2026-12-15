import {
  ApplicationConfig,
  inject,
  provideAppInitializer,
  provideBrowserGlobalErrorListeners,
} from '@angular/core';
import { provideHttpClient, withFetch, withInterceptors } from '@angular/common/http';
import {
  TitleStrategy,
  provideRouter,
  withComponentInputBinding,
  withInMemoryScrolling,
} from '@angular/router';

import { provideClientHydration, withNoIncrementalHydration } from '@angular/platform-browser';

import { routes } from './app.routes';
import { PageMetaStrategy } from './core/seo/page-meta.strategy';
import { ReadingPreferences } from './core/account/reading-preferences';
import { authInterceptor } from './core/auth/auth.interceptor';
import { AuthService } from './core/auth/auth.service';

export const appConfig: ApplicationConfig = {
  providers: [
    provideBrowserGlobalErrorListeners(),
    provideHttpClient(withFetch(), withInterceptors([authInterceptor])),
    // Recupera la sesión desde la cookie sin bloquear el primer pintado (en el servidor no hace nada).
    provideAppInitializer(() => {
      inject(ReadingPreferences);
      void inject(AuthService).restore();
    }),
    provideRouter(
      routes,
      withComponentInputBinding(),
      withInMemoryScrolling({ scrollPositionRestoration: 'top', anchorScrolling: 'enabled' }),
    ),
    { provide: TitleStrategy, useClass: PageMetaStrategy },
    // Sin réplica de eventos ni hidratación incremental (activa por defecto en Angular 22): ambas
    // inyectan en el HTML un script en línea (jsaction) que la CSP bloquea (ADR-018).
    provideClientHydration(withNoIncrementalHydration()),
  ],
};
