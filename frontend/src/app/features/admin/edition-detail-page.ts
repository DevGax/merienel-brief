import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { ActivatedRoute, RouterLink } from '@angular/router';

import { problemMessage, problemOf } from '../../core/api/problem';
import { AdminApi } from './admin-api';
import {
  AdminEditionDetail,
  ArticleKind,
  EDITION_KIND_LABELS,
  EDITION_STATUS_LABELS,
  EditionSlot,
  KIND_LABELS,
  SLOT_LABELS,
  STATUS_LABELS,
  duration,
  longDate,
} from './admin.models';

interface Draft {
  articleId: string;
  headline: string;
  kind: ArticleKind;
  category: string;
  readingTimeSeconds: number;
}

function slotFor(kind: ArticleKind, index: number): EditionSlot {
  if (index === 0) return 'lead';
  return kind === 'news' ? 'news' : kind === 'brief' ? 'brief' : 'explainer';
}

/**
 * Una edición: composición explicada (qué entró, qué se quedó fuera y por qué), composición manual y
 * publicación. Solo se publica la de hoy; una reducida pide confirmación expresa.
 */
@Component({
  selector: 'mb-admin-edition-detail',
  imports: [RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <p class="meta"><a routerLink="/admin/ediciones">← Ediciones</a></p>
    <h1>Edición del {{ title() }}</h1>
    <p class="form-status" [class.is-error]="isError()" role="status">{{ message() }}</p>

    @if (detail(); as d) {
      @if (d.edition; as e) {
        <p>
          <span
            class="pill"
            [class.is-good]="e.status === 'published'"
            [class.is-info]="e.status === 'ready'"
            >{{ statuses[e.status] }}</span
          >
          <span class="pill" [class.is-warn]="e.kind === 'reduced'">{{ kinds[e.kind] }}</span>
          <span class="meta"
            >Nº {{ e.number }} · {{ d.pieces.length }} piezas · {{ time(e.totalSeconds) }}</span
          >
        </p>
        @if (d.editorNote) {
          <p class="meta">Nota a los lectores: «{{ d.editorNote }}»</p>
        }
      } @else {
        <p>Todavía no hay edición para este día.</p>
      }

      <div class="actions">
        @if (d.canPrepare && !composing()) {
          <button type="button" class="button small" [disabled]="busy()" (click)="prepare()">
            {{ d.edition ? 'Volver a preparar' : 'Preparar automáticamente' }}
          </button>
          <button
            type="button"
            class="button secondary small"
            [disabled]="busy()"
            (click)="startCompose(d)"
          >
            Componer a mano
          </button>
        }
        @if (d.canPublish && !composing()) {
          @if (d.edition?.kind === 'reduced') {
            <label class="choice">
              <input
                type="checkbox"
                [checked]="confirmReduced()"
                (change)="confirmReduced.set($any($event.target).checked)"
              />
              Publicar como edición reducida
            </label>
          }
          <button
            type="button"
            class="button small"
            [disabled]="busy() || (d.edition?.kind === 'reduced' && !confirmReduced())"
            (click)="publish()"
          >
            Publicar ahora
          </button>
        }
      </div>

      @if (composing()) {
        <section aria-labelledby="compose-title">
          <h2 id="compose-title">Composición manual</h2>
          <p class="meta">
            La primera pieza es la principal. De {{ d.rules.minReducedPieces }} a 10 piezas; con
            menos de {{ d.rules.minPieces }} la edición es reducida. Total:
            {{ time(draftSeconds()) }} (orientativo: {{ time(d.rules.maxTotalSeconds) }}).
          </p>
          <ol class="draft">
            @for (p of draft(); track p.articleId; let i = $index, last = $last) {
              <li>
                <span class="pill">{{ slots[slotOf(p, i)] }}</span>
                {{ p.headline }}
                <span class="meta">· {{ p.category }} · {{ time(p.readingTimeSeconds) }}</span>
                <span class="row-actions">
                  <button
                    type="button"
                    class="link-button"
                    [disabled]="i === 0"
                    (click)="move(i, -1)"
                    [attr.aria-label]="'Subir ' + p.headline"
                  >
                    Subir
                  </button>
                  <button
                    type="button"
                    class="link-button"
                    [disabled]="last"
                    (click)="move(i, 1)"
                    [attr.aria-label]="'Bajar ' + p.headline"
                  >
                    Bajar
                  </button>
                  <button
                    type="button"
                    class="link-button"
                    (click)="remove(i)"
                    [attr.aria-label]="'Quitar ' + p.headline"
                  >
                    Quitar
                  </button>
                </span>
              </li>
            }
          </ol>
          <h3>Disponibles</h3>
          <ul class="draft">
            @for (c of pool(); track c.articleId) {
              <li>
                {{ c.headline }}
                <span class="meta"
                  >· {{ articleKinds[c.kind] }} · {{ c.category }} ·
                  {{ time(c.readingTimeSeconds) }}</span
                >
                <button
                  type="button"
                  class="link-button"
                  (click)="add(c)"
                  [attr.aria-label]="'Añadir ' + c.headline"
                >
                  Añadir
                </button>
              </li>
            } @empty {
              <li class="meta">No hay más artículos aprobados disponibles.</li>
            }
          </ul>
          <div class="actions">
            <button
              type="button"
              class="button small"
              [disabled]="busy() || draft().length < d.rules.minReducedPieces"
              (click)="saveCompose()"
            >
              Guardar composición
            </button>
            <button type="button" class="button secondary small" (click)="composing.set(false)">
              Cancelar
            </button>
          </div>
        </section>
      } @else {
        @if (d.pieces.length > 0) {
          <h2>Piezas</h2>
          <table class="desk-table">
            <thead>
              <tr>
                <th scope="col" class="num">#</th>
                <th scope="col">Hueco</th>
                <th scope="col">Titular</th>
                <th scope="col">Sección</th>
                <th scope="col">Estado</th>
                <th scope="col" class="num">Lectura</th>
              </tr>
            </thead>
            <tbody>
              @for (p of d.pieces; track p.articleId) {
                <tr>
                  <td class="num">{{ p.position }}</td>
                  <td>{{ slots[p.slot] }}</td>
                  <td>
                    <a [routerLink]="['/admin/articulos', p.articleId]">{{ p.headline }}</a>
                  </td>
                  <td>{{ p.category }}</td>
                  <td>{{ articleStatuses[p.status] }}</td>
                  <td class="num">{{ time(p.readingTimeSeconds) }}</td>
                </tr>
              }
            </tbody>
          </table>
        }

        @if (d.rationale; as r) {
          <h2>Por qué esta selección</h2>
          <p class="meta">{{ r.automatic ? 'Composición automática' : 'Composición manual' }}</p>
          @if (r.selected?.length) {
            <h3>Elegidas</h3>
            <ul>
              @for (s of r.selected; track s.articleId) {
                <li>
                  {{ s.headline }} — <span class="meta">{{ s.reason }}</span>
                </li>
              }
            </ul>
          }
          @if (r.excluded?.length) {
            <h3>Fuera de esta edición</h3>
            <ul>
              @for (s of r.excluded; track s.articleId) {
                <li>
                  {{ s.headline }} — <span class="meta">{{ s.reason }}</span>
                </li>
              }
            </ul>
          }
          @if (r.expired?.length) {
            <h3>Archivadas por caducidad</h3>
            <ul>
              @for (s of r.expired; track s.articleId) {
                <li>
                  {{ s.headline }} — <span class="meta">{{ s.reason }}</span>
                </li>
              }
            </ul>
          }
        }

        @if (d.available.length > 0 && d.canPrepare) {
          <h2>Aprobados disponibles</h2>
          <ul>
            @for (c of d.available; track c.articleId) {
              <li>
                <a [routerLink]="['/admin/articulos', c.articleId]">{{ c.headline }}</a>
                <span class="meta"
                  >· {{ articleKinds[c.kind] }} · {{ c.category }} ·
                  {{ time(c.readingTimeSeconds) }}</span
                >
              </li>
            }
          </ul>
        }
      }
    } @else if (failed()) {
      <p role="alert">No se ha podido cargar la edición.</p>
    } @else {
      <p role="status">Cargando…</p>
    }
  `,
  styles: `
    .draft {
      padding-inline-start: var(--sp-5);
    }
    .draft li {
      padding-block: var(--sp-2);
      border-bottom: var(--rule-thin);
    }
    .row-actions {
      display: inline-flex;
      gap: var(--sp-3);
      margin-inline-start: var(--sp-3);
    }
  `,
})
export class EditionDetailPage {
  private readonly api = inject(AdminApi);
  protected readonly date = inject(ActivatedRoute).snapshot.paramMap.get('fecha') ?? '';
  protected readonly statuses = EDITION_STATUS_LABELS;
  protected readonly kinds = EDITION_KIND_LABELS;
  protected readonly slots = SLOT_LABELS;
  protected readonly articleKinds = KIND_LABELS;
  protected readonly articleStatuses = STATUS_LABELS;
  protected readonly time = duration;

  protected readonly detail = signal<AdminEditionDetail | null>(null);
  protected readonly failed = signal(false);
  protected readonly busy = signal(false);
  protected readonly message = signal('');
  protected readonly isError = signal(false);
  protected readonly confirmReduced = signal(false);
  protected readonly composing = signal(false);
  protected readonly draft = signal<Draft[]>([]);
  private readonly candidates = signal<Draft[]>([]);

  protected readonly title = computed(() =>
    /^\d{4}-\d{2}-\d{2}$/.test(this.date) ? longDate(this.date) : this.date,
  );
  protected readonly draftSeconds = computed(() =>
    this.draft().reduce((sum, p) => sum + p.readingTimeSeconds, 0),
  );
  protected readonly pool = computed(() => {
    const chosen = new Set(this.draft().map((p) => p.articleId));
    return this.candidates().filter((c) => !chosen.has(c.articleId));
  });

  constructor() {
    void this.reload();
  }

  protected slotOf(p: Draft, index: number): EditionSlot {
    return slotFor(p.kind, index);
  }

  protected async prepare(): Promise<void> {
    await this.run(async () => {
      const { result, detail } = await this.api.prepare(this.date);
      this.detail.set(detail);
      return result.message;
    });
  }

  protected async publish(): Promise<void> {
    await this.run(async () => {
      const result = await this.api.publish(this.date, this.confirmReduced());
      this.detail.set(result.detail);
      return result.published ? 'Edición publicada.' : 'La edición ya estaba publicada.';
    });
  }

  protected startCompose(d: AdminEditionDetail): void {
    const current: Draft[] = d.pieces.map((p) => ({
      articleId: p.articleId,
      headline: p.headline,
      kind: p.kind,
      category: p.category,
      readingTimeSeconds: p.readingTimeSeconds,
    }));
    this.draft.set(current);
    this.candidates.set([...current, ...d.available.map((c) => ({ ...c }))]);
    this.composing.set(true);
  }

  protected move(index: number, delta: number): void {
    const list = [...this.draft()];
    const [item] = list.splice(index, 1);
    list.splice(index + delta, 0, item);
    this.draft.set(list);
  }

  protected remove(index: number): void {
    this.draft.set(this.draft().filter((_, i) => i !== index));
  }

  protected add(candidate: Draft): void {
    this.draft.set([...this.draft(), candidate]);
  }

  protected async saveCompose(): Promise<void> {
    const pieces = this.draft().map((p, i) => ({
      articleId: p.articleId,
      slot: slotFor(p.kind, i),
    }));
    await this.run(async () => {
      this.detail.set(await this.api.compose(this.date, pieces, null));
      this.composing.set(false);
      return 'Composición guardada. La edición está lista.';
    });
  }

  private async reload(): Promise<void> {
    try {
      this.detail.set(await this.api.edition(this.date));
    } catch {
      this.failed.set(true);
    }
  }

  private async run(action: () => Promise<string>): Promise<void> {
    this.busy.set(true);
    try {
      this.message.set(await action());
      this.isError.set(false);
    } catch (error) {
      this.isError.set(true);
      this.message.set(problemMessage(problemOf(error), 'No se ha podido completar la acción.'));
    } finally {
      this.busy.set(false);
    }
  }
}
