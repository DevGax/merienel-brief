import { Injectable, inject } from '@angular/core';
import { Meta, Title } from '@angular/platform-browser';
import { RouterStateSnapshot, TitleStrategy } from '@angular/router';

const SITE = 'MERIENEL BRIEF';
const DEFAULT_DESCRIPTION =
  'Una publicación digital de conocimiento: una edición al día, diez minutos de lectura. Diez minutos al día. Un mundo más por descubrir.';

/**
 * Título «Página · MERIENEL BRIEF», meta descripción por ruta (`data.description`) y
 * `robots: noindex` en las páginas privadas o de cuenta (`data.noindex`).
 */
@Injectable({ providedIn: 'root' })
export class PageMetaStrategy extends TitleStrategy {
  private readonly title = inject(Title);
  private readonly meta = inject(Meta);

  override updateTitle(snapshot: RouterStateSnapshot): void {
    const pageTitle = this.buildTitle(snapshot);
    this.title.setTitle(
      pageTitle && pageTitle !== SITE ? `${pageTitle} · ${SITE}` : `${SITE} — Diez minutos al día`,
    );

    let route = snapshot.root;
    while (route.firstChild) route = route.firstChild;
    const description = (route.data['description'] as string | undefined) ?? DEFAULT_DESCRIPTION;
    this.meta.updateTag({ name: 'description', content: description });
    if (route.data['noindex']) this.meta.updateTag({ name: 'robots', content: 'noindex' });
    else this.meta.removeTag("name='robots'");
  }
}
