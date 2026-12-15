import { Routes } from '@angular/router';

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
  {
    path: '**',
    title: 'Página no encontrada',
    loadComponent: () => import('./features/not-found/not-found').then((m) => m.NotFound),
  },
];
