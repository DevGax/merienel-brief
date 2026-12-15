import { Component } from '@angular/core';
import { RouterOutlet } from '@angular/router';

import { SiteFooter } from './shared/ui/site-footer/site-footer';
import { SiteHeader } from './shared/ui/site-header/site-header';

@Component({
  selector: 'app-root',
  imports: [RouterOutlet, SiteHeader, SiteFooter],
  template: `
    <mb-site-header />
    <main id="contenido" tabindex="-1">
      <router-outlet />
    </main>
    <mb-site-footer />
  `,
  styles: `
    :host {
      display: flex;
      flex-direction: column;
      min-block-size: 100dvh;
    }
    main {
      flex: 1;
      outline: none;
    }
  `,
})
export class App {}
