import { Routes } from '@angular/router';

import { roleGuard } from './role.guard';

/** Rutas de la mesa de redacción: Editor y Admin; ajustes, usuarios y fuentes solo Admin. */
export const adminRoutes: Routes = [
  {
    path: '',
    canActivate: [roleGuard('Editor', 'Admin')],
    loadComponent: () => import('./admin-shell').then((m) => m.AdminShell),
    children: [
      {
        path: '',
        title: 'Redacción · Resumen',
        data: { noindex: true },
        loadComponent: () => import('./overview-page').then((m) => m.OverviewPage),
      },
      {
        path: 'articulos',
        title: 'Redacción · Artículos',
        data: { noindex: true },
        loadComponent: () => import('./articles-page').then((m) => m.ArticlesPage),
      },
      {
        path: 'articulos/:id',
        title: 'Redacción · Revisión',
        data: { noindex: true },
        loadComponent: () => import('./article-review-page').then((m) => m.ArticleReviewPage),
      },
      {
        path: 'ediciones',
        title: 'Redacción · Ediciones',
        data: { noindex: true },
        loadComponent: () => import('./editions-page').then((m) => m.EditionsPage),
      },
      {
        path: 'ediciones/:fecha',
        title: 'Redacción · Edición',
        data: { noindex: true },
        loadComponent: () => import('./edition-detail-page').then((m) => m.EditionDetailPage),
      },
      {
        path: 'ejecuciones',
        title: 'Redacción · Ejecuciones',
        data: { noindex: true },
        loadComponent: () => import('./runs-page').then((m) => m.RunsPage),
      },
      {
        path: 'ia',
        title: 'Redacción · IA',
        data: { noindex: true },
        loadComponent: () => import('./ai-page').then((m) => m.AiPage),
      },
      {
        path: 'auditoria',
        title: 'Redacción · Auditoría',
        data: { noindex: true },
        loadComponent: () => import('./audit-page').then((m) => m.AuditPage),
      },
      {
        path: 'fuentes',
        title: 'Redacción · Fuentes',
        data: { noindex: true },
        canActivate: [roleGuard('Admin')],
        loadComponent: () => import('./sources-page').then((m) => m.SourcesPage),
      },
      {
        path: 'ajustes',
        title: 'Redacción · Ajustes',
        data: { noindex: true },
        canActivate: [roleGuard('Admin')],
        loadComponent: () => import('./settings-page').then((m) => m.SettingsPage),
      },
      {
        path: 'usuarios',
        title: 'Redacción · Usuarios',
        data: { noindex: true },
        canActivate: [roleGuard('Admin')],
        loadComponent: () => import('./users-page').then((m) => m.UsersPage),
      },
    ],
  },
];
