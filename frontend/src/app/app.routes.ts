import { Routes } from '@angular/router';

import { authGuard, guestGuard } from './core/auth/auth.guards';
import { readingAvailableGuard } from './core/reading/reading.guards';

export const routes: Routes = [
  {
    path: '',
    title: 'MERIENEL BRIEF',
    loadComponent: () => import('./features/landing/landing').then((m) => m.Landing),
  },
  {
    path: 'concepto',
    title: 'El concepto',
    data: {
      description:
        'Cómo funciona MERIENEL BRIEF: una edición diaria compartida, diez minutos de lectura y fuentes a la vista.',
    },
    loadComponent: () => import('./features/concept/concept').then((m) => m.Concept),
  },
  {
    path: 'privacidad',
    title: 'Política de privacidad',
    data: { description: 'Qué datos trata MERIENEL BRIEF, para qué y durante cuánto tiempo.' },
    loadComponent: () => import('./features/legal/privacy').then((m) => m.Privacy),
  },
  {
    path: 'terminos',
    title: 'Términos de uso',
    data: { description: 'Condiciones de uso de MERIENEL BRIEF.' },
    loadComponent: () => import('./features/legal/terms').then((m) => m.Terms),
  },
  // Cuenta (M3): solo en el cliente, nunca prerenderizadas ni indexables.
  {
    path: 'registro',
    title: 'Crear cuenta',
    data: { noindex: true },
    canActivate: [guestGuard],
    loadComponent: () => import('./features/account/register').then((m) => m.Register),
  },
  {
    path: 'entrar',
    title: 'Entrar',
    data: { noindex: true },
    canActivate: [guestGuard],
    loadComponent: () => import('./features/account/login').then((m) => m.Login),
  },
  {
    path: 'verificar-email',
    title: 'Confirmar correo',
    data: { noindex: true },
    loadComponent: () => import('./features/account/verify-email').then((m) => m.VerifyEmail),
  },
  {
    path: 'recuperar-contrasena',
    title: 'Recuperar contraseña',
    data: { noindex: true },
    loadComponent: () => import('./features/account/forgot-password').then((m) => m.ForgotPassword),
  },
  {
    path: 'restablecer-contrasena',
    title: 'Nueva contraseña',
    data: { noindex: true },
    loadComponent: () => import('./features/account/reset-password').then((m) => m.ResetPassword),
  },
  {
    path: 'perfil',
    title: 'Tu cuenta',
    data: { noindex: true },
    canActivate: [authGuard],
    loadComponent: () => import('./features/account/profile').then((m) => m.Profile),
  },
  // Lectura (M4): privada, solo en el cliente y sin indexar.
  {
    path: 'hoy',
    title: 'La edición de hoy',
    data: { noindex: true },
    canActivate: [authGuard, readingAvailableGuard],
    loadComponent: () => import('./features/edition/edition-page').then((m) => m.EditionPage),
  },
  {
    path: 'hoy/:slug',
    title: 'Artículo',
    data: { noindex: true },
    canActivate: [authGuard, readingAvailableGuard],
    loadComponent: () => import('./features/article/article-page').then((m) => m.ArticlePage),
  },
  {
    path: 'cierre',
    title: 'Tu lectura de hoy',
    data: { noindex: true },
    canActivate: [authGuard],
    loadComponent: () => import('./features/closing/closing-page').then((m) => m.ClosingPage),
  },
  // Archivo y búsqueda (M8): privados, sin indexar. El artículo del archivo reutiliza la página de
  // lectura; la sesión con reloj solo se abre si la política del archivo lo pide.
  {
    path: 'archivo',
    title: 'El archivo',
    data: { noindex: true },
    canActivate: [authGuard],
    loadComponent: () => import('./features/archive/archive-page').then((m) => m.ArchivePage),
  },
  {
    path: 'archivo/:fecha',
    title: 'Edición del archivo',
    data: { noindex: true },
    canActivate: [authGuard],
    loadComponent: () => import('./features/edition/edition-page').then((m) => m.EditionPage),
  },
  {
    path: 'archivo/:fecha/:slug',
    title: 'Artículo del archivo',
    data: { noindex: true },
    canActivate: [authGuard],
    loadComponent: () => import('./features/article/article-page').then((m) => m.ArticlePage),
  },
  {
    path: 'buscar',
    title: 'Buscar',
    data: { noindex: true },
    canActivate: [authGuard],
    loadComponent: () => import('./features/search/search-page').then((m) => m.SearchPage),
  },
  {
    path: 'biblioteca',
    title: 'Tu biblioteca',
    data: { noindex: true },
    canActivate: [authGuard],
    loadComponent: () => import('./features/library/library-page').then((m) => m.LibraryPage),
  },
  // Mesa de redacción (M7): Editor y Admin (el rol se comprueba dentro, en el chunk perezoso).
  {
    path: 'admin',
    data: { noindex: true },
    canActivate: [authGuard],
    loadChildren: () => import('./features/admin/admin.routes').then((m) => m.adminRoutes),
  },
  {
    path: '**',
    title: 'Página no encontrada',
    loadComponent: () => import('./features/not-found/not-found').then((m) => m.NotFound),
  },
];
