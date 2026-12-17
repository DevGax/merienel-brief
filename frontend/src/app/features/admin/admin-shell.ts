import {
  ChangeDetectionStrategy,
  Component,
  ViewEncapsulation,
  computed,
  inject,
} from '@angular/core';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';

import { AuthService } from '../../core/auth/auth.service';

interface NavItem {
  path: string;
  label: string;
  adminOnly?: boolean;
  exact?: boolean;
}

const NAV: NavItem[] = [
  { path: '/admin', label: 'Resumen', exact: true },
  { path: '/admin/articulos', label: 'Artículos' },
  { path: '/admin/ediciones', label: 'Ediciones' },
  { path: '/admin/ejecuciones', label: 'Ejecuciones' },
  { path: '/admin/ia', label: 'IA' },
  { path: '/admin/fuentes', label: 'Fuentes', adminOnly: true },
  { path: '/admin/ajustes', label: 'Ajustes', adminOnly: true },
  { path: '/admin/usuarios', label: 'Usuarios', adminOnly: true },
  { path: '/admin/auditoria', label: 'Auditoría' },
];

/** Mesa de redacción: navegación lateral y área de trabajo (docs/UX_UI.md §4.8). */
@Component({
  selector: 'mb-admin-shell',
  imports: [RouterOutlet, RouterLink, RouterLinkActive],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'desk' },
  template: `
    <nav class="desk-nav" aria-label="Redacción">
      <p class="title">Redacción</p>
      <ul>
        @for (item of nav(); track item.path) {
          <li>
            <a
              [routerLink]="item.path"
              routerLinkActive="active"
              [routerLinkActiveOptions]="{ exact: !!item.exact }"
              ariaCurrentWhenActive="page"
              >{{ item.label }}</a
            >
          </li>
        }
      </ul>
    </nav>
    <div class="desk-main">
      <router-outlet />
    </div>
  `,
  // Sin encapsulación: la hoja de la mesa (todo bajo .desk) se carga solo con esta zona perezosa.
  encapsulation: ViewEncapsulation.None,
  styleUrl: './admin-desk.css',
})
export class AdminShell {
  private readonly auth = inject(AuthService);
  private readonly isAdmin = computed(() => this.auth.user()?.roles.includes('Admin') ?? false);
  protected readonly nav = computed(() => NAV.filter((item) => !item.adminOnly || this.isAdmin()));
}
