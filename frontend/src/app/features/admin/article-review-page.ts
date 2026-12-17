import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  inject,
  signal,
  viewChild,
} from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, RouterLink } from '@angular/router';

import { problemMessage, problemOf } from '../../core/api/problem';
import { AdminApi } from './admin-api';
import {
  AdminArticleDetail,
  AdminClaim,
  ClaimSupport,
  DECISION_LABELS,
  KIND_LABELS,
  ReviewDecision,
  STATUS_LABELS,
  SUPPORT_LABELS,
  dateTime,
  duration,
} from './admin.models';

const NOTE_REQUIRED: ReviewDecision[] = ['reject', 'archive'];
const VERDICTS: ClaimSupport[] = ['supported', 'partial', 'unsupported', 'contradicted'];

/**
 * Revisión de un artículo (docs/UX_UI.md §4.8): texto a la izquierda; fuentes, afirmaciones con su
 * evidencia, evaluaciones e historial a la derecha. Cada decisión se confirma en un diálogo y
 * rechazar o archivar exige nota. El servidor aplica las mismas puertas que al pipeline.
 */
@Component({
  selector: 'mb-admin-article-review',
  imports: [RouterLink, ReactiveFormsModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <p class="meta"><a routerLink="/admin/articulos">← Artículos</a></p>
    @if (article(); as a) {
      <header class="head">
        <p class="meta">
          {{ kinds[a.kind] }} · {{ a.category }} · {{ time(a.readingTimeSeconds) }} · origen
          {{ a.origin }}{{ a.promptVersion ? ' · ' + a.promptVersion : '' }}
        </p>
        <h1>{{ a.headline }}</h1>
        <p>
          <span class="pill" [class.is-info]="a.status === 'pendingReview'">{{
            labels[a.status]
          }}</span>
          @if (a.qualityScore !== null) {
            <span class="pill">Calidad {{ a.qualityScore.toFixed(2) }}</span>
          }
          @if (a.isSensitive) {
            <span class="pill is-warn">Tema sensible</span>
          }
        </p>
      </header>

      <p class="form-status" [class.is-error]="isError()" role="status">{{ message() }}</p>

      <div class="columns">
        <section aria-labelledby="text-title">
          <h2 id="text-title">Texto</h2>
          @if (editing()) {
            <form class="form" [formGroup]="form" (ngSubmit)="saveEdit()">
              <div class="field">
                <label for="e-headline">Titular</label>
                <input id="e-headline" formControlName="headline" maxlength="160" />
              </div>
              <div class="field">
                <label for="e-sub">Subtítulo</label>
                <input id="e-sub" formControlName="subheadline" maxlength="300" />
              </div>
              <div class="field">
                <label for="e-summary">Resumen</label>
                <textarea id="e-summary" formControlName="summary" maxlength="600"></textarea>
              </div>
              <div class="field">
                <label for="e-body">Cuerpo (Markdown)</label>
                <textarea id="e-body" formControlName="bodyMarkdown" rows="16"></textarea>
              </div>
              <div class="field">
                <label for="e-context">Contexto</label>
                <textarea id="e-context" formControlName="context"></textarea>
              </div>
              <div class="field">
                <label for="e-facts">Datos clave (uno por línea, de 1 a 5)</label>
                <textarea id="e-facts" formControlName="keyFacts"></textarea>
              </div>
              <div class="field">
                <label for="e-notes">Nota para el historial</label>
                <input id="e-notes" formControlName="notes" maxlength="2000" />
              </div>
              <div class="actions">
                <button type="submit" class="button small" [disabled]="busy() || form.invalid">
                  Guardar cambios
                </button>
                <button type="button" class="button secondary small" (click)="editing.set(false)">
                  Cancelar
                </button>
              </div>
            </form>
          } @else {
            @if (a.canEdit) {
              <p>
                <button type="button" class="link-button" (click)="startEdit(a)">
                  Corregir el texto
                </button>
              </p>
            }
            <p class="lede">{{ a.subheadline }}</p>
            <p><strong>Resumen.</strong> {{ a.summary }}</p>
            <div class="body">{{ a.bodyMarkdown }}</div>
            @if (a.context) {
              <h3>Contexto</h3>
              <p>{{ a.context }}</p>
            }
            <h3>Datos clave</h3>
            <ul>
              @for (fact of a.keyFacts; track $index) {
                <li>{{ fact }}</li>
              }
            </ul>
            @if (a.questions.length > 0) {
              <h3>Preguntas</h3>
              <ol>
                @for (q of a.questions; track $index) {
                  <li>
                    {{ q.prompt }}
                    <span class="meta">— correcta: {{ q.options[q.correctOption] }}</span>
                  </li>
                }
              </ol>
            }
          }
        </section>

        <aside aria-label="Verificación">
          <h2>Decisión</h2>
          @if (a.blockers.length > 0) {
            <ul class="alerts" aria-label="Impide aprobar">
              @for (b of a.blockers; track b) {
                <li>{{ b }}</li>
              }
            </ul>
          }
          @if (a.allowedDecisions.length === 0) {
            <p class="meta">Sin decisiones disponibles en este estado.</p>
          } @else {
            <div class="actions">
              @for (d of a.allowedDecisions; track d) {
                <button
                  type="button"
                  class="button small"
                  [class.secondary]="d !== 'approve'"
                  [class.danger]="d === 'reject'"
                  [disabled]="busy()"
                  (click)="ask(d)"
                >
                  {{ decisions[d] }}
                </button>
              }
            </div>
          }

          <h2>Fuentes</h2>
          <ol class="sources">
            @for (s of a.sources; track s.id) {
              <li>
                <a [href]="s.citedUrl" target="_blank" rel="noopener noreferrer">{{
                  s.citedTitle
                }}</a>
                <span class="meta"> · {{ s.publisher }} · {{ s.role }}</span>
                @if (s.excerpt) {
                  <blockquote>{{ s.excerpt }}</blockquote>
                } @else if (s.sourceItemId) {
                  <p class="meta">La licencia no permite guardar extracto.</p>
                }
              </li>
            }
          </ol>

          <h2>Afirmaciones</h2>
          <ol class="claims">
            @for (c of a.claims; track c.id) {
              <li>
                <p>
                  <strong>C{{ c.position }}</strong>
                  @if (c.importance === 'key') {
                    <span class="pill">Clave</span>
                  }
                  <span class="pill" [class.is-good]="c.isBacked" [class.is-bad]="!c.isBacked">{{
                    support[c.support]
                  }}</span>
                  {{ c.text }}
                </p>
                @for (e of c.evidence; track $index) {
                  <p class="meta">
                    Evidencia: «{{ e.quote ?? '—' }}» ({{ sourceName(a, e.sourceItemId) }},
                    {{ e.locator }})
                  </p>
                }
                @if (a.status === 'pendingReview') {
                  @if (verifying() === c.id) {
                    <form class="form verify" [formGroup]="claimForm" (ngSubmit)="verify(c)">
                      <div class="field">
                        <label [for]="'v-support-' + c.id">Resultado</label>
                        <select [id]="'v-support-' + c.id" formControlName="support">
                          @for (v of verdicts; track v) {
                            <option [value]="v">{{ support[v] }}</option>
                          }
                        </select>
                      </div>
                      <div class="field">
                        <label [for]="'v-source-' + c.id">Fuente consultada</label>
                        <select [id]="'v-source-' + c.id" formControlName="sourceItemId">
                          <option value="">Ninguna</option>
                          @for (s of a.sources; track s.id) {
                            @if (s.sourceItemId) {
                              <option [value]="s.sourceItemId">{{ s.citedTitle }}</option>
                            }
                          }
                        </select>
                      </div>
                      <div class="field">
                        <label [for]="'v-quote-' + c.id"
                          >Cita literal del extracto (opcional)</label
                        >
                        <input [id]="'v-quote-' + c.id" formControlName="quote" maxlength="300" />
                      </div>
                      <div class="field">
                        <label [for]="'v-notes-' + c.id">Cómo lo has comprobado</label>
                        <input [id]="'v-notes-' + c.id" formControlName="notes" maxlength="1000" />
                      </div>
                      <div class="actions">
                        <button
                          type="submit"
                          class="button small"
                          [disabled]="busy() || claimForm.invalid"
                        >
                          Registrar verificación
                        </button>
                        <button
                          type="button"
                          class="button secondary small"
                          (click)="verifying.set(null)"
                        >
                          Cancelar
                        </button>
                      </div>
                    </form>
                  } @else {
                    <button type="button" class="link-button" (click)="startVerify(c)">
                      Verificar
                    </button>
                  }
                }
              </li>
            }
          </ol>

          <h2>Evaluaciones</h2>
          @for (e of a.evaluations; track $index) {
            <div class="evaluation">
              <p>
                <strong>{{ e.evaluator }}</strong> · {{ e.overallScore.toFixed(2) }} ·
                {{ e.decision }}
                <span class="meta">· {{ when(e.createdAt) }}</span>
              </p>
              @if (e.reasons.length > 0) {
                <ul>
                  @for (r of e.reasons; track $index) {
                    <li>{{ r }}</li>
                  }
                </ul>
              }
            </div>
          } @empty {
            <p class="meta">Sin evaluaciones.</p>
          }

          <h2>Historial</h2>
          <ol class="history">
            @for (r of a.reviews; track $index) {
              <li>
                <span class="meta">{{ when(r.createdAt) }}</span> · {{ r.action }}:
                {{ labels[r.fromStatus] }} → {{ labels[r.toStatus] }}
                @if (r.notes) {
                  — {{ r.notes }}
                }
              </li>
            }
          </ol>
        </aside>
      </div>

      <dialog #confirm aria-labelledby="confirm-title" (close)="pending.set(null)">
        @if (pending(); as d) {
          <form method="dialog" class="form" (submit)="$event.preventDefault(); decide(a, d)">
            <h2 id="confirm-title">{{ decisions[d] }} «{{ a.headline }}»</h2>
            <div class="field">
              <label for="decision-notes">
                Nota{{ noteRequired(d) ? ' (obligatoria)' : ' (opcional)' }}
              </label>
              <textarea
                id="decision-notes"
                #notes
                maxlength="2000"
                [required]="noteRequired(d)"
              ></textarea>
            </div>
            <div class="actions">
              <button
                type="submit"
                class="button small"
                [class.danger]="d === 'reject'"
                [disabled]="busy()"
              >
                Confirmar
              </button>
              <button
                type="button"
                class="button secondary small"
                (click)="confirmDialog().nativeElement.close()"
              >
                Cancelar
              </button>
            </div>
          </form>
        }
      </dialog>
    } @else if (loadFailed()) {
      <p role="alert">No se ha podido cargar el artículo.</p>
    } @else {
      <p role="status">Cargando…</p>
    }
  `,
  styles: `
    .columns {
      display: grid;
      grid-template-columns: minmax(0, 3fr) minmax(0, 2fr);
      gap: var(--sp-6);
    }
    @media (max-width: 64rem) {
      .columns {
        grid-template-columns: 1fr;
      }
    }
    .lede {
      font-size: 1.0625rem;
      color: var(--c-ink-2);
    }
    .body {
      font-family: var(--font-serif);
      font-size: var(--fs-body);
      line-height: var(--lh-body);
      white-space: pre-wrap;
    }
    aside {
      padding-inline-start: var(--sp-5);
      border-inline-start: var(--rule-thin);
    }
    blockquote {
      margin: var(--sp-2) 0;
      padding-inline-start: var(--sp-3);
      border-inline-start: 3px solid var(--c-rule);
      color: var(--c-ink-2);
    }
    .sources li,
    .claims li {
      margin-block-end: var(--sp-3);
    }
    .verify {
      padding: var(--sp-3);
      background: var(--c-paper-raised);
    }
  `,
})
export class ArticleReviewPage {
  private readonly api = inject(AdminApi);
  private readonly fb = inject(NonNullableFormBuilder);
  private readonly id = inject(ActivatedRoute).snapshot.paramMap.get('id') ?? '';
  protected readonly confirmDialog = viewChild.required<ElementRef<HTMLDialogElement>>('confirm');
  private readonly notesInput = viewChild<ElementRef<HTMLTextAreaElement>>('notes');

  protected readonly labels = STATUS_LABELS;
  protected readonly kinds = KIND_LABELS;
  protected readonly decisions = DECISION_LABELS;
  protected readonly support = SUPPORT_LABELS;
  protected readonly verdicts = VERDICTS;
  protected readonly time = duration;
  protected readonly when = dateTime;

  protected readonly article = signal<AdminArticleDetail | null>(null);
  protected readonly loadFailed = signal(false);
  protected readonly busy = signal(false);
  protected readonly message = signal('');
  protected readonly isError = signal(false);
  protected readonly editing = signal(false);
  protected readonly verifying = signal<string | null>(null);
  protected readonly pending = signal<ReviewDecision | null>(null);

  protected readonly form = this.fb.group({
    headline: ['', [Validators.required, Validators.maxLength(160)]],
    subheadline: ['', Validators.maxLength(300)],
    summary: ['', [Validators.required, Validators.maxLength(600)]],
    bodyMarkdown: ['', Validators.required],
    context: [''],
    keyFacts: ['', Validators.required],
    notes: [''],
  });

  protected readonly claimForm = this.fb.group({
    support: ['supported' as ClaimSupport, Validators.required],
    sourceItemId: [''],
    quote: [''],
    notes: ['', Validators.required],
  });

  constructor() {
    this.api.article(this.id).then(
      (a) => this.article.set(a),
      () => this.loadFailed.set(true),
    );
  }

  protected noteRequired(decision: ReviewDecision): boolean {
    return NOTE_REQUIRED.includes(decision);
  }

  protected sourceName(a: AdminArticleDetail, sourceItemId: string): string {
    return a.sources.find((s) => s.sourceItemId === sourceItemId)?.publisher ?? 'fuente';
  }

  protected ask(decision: ReviewDecision): void {
    this.pending.set(decision);
    this.confirmDialog().nativeElement.showModal();
  }

  protected async decide(a: AdminArticleDetail, decision: ReviewDecision): Promise<void> {
    const notes = this.notesInput()?.nativeElement.value.trim() ?? '';
    if (this.noteRequired(decision) && !notes) {
      this.notesInput()?.nativeElement.focus();
      return;
    }
    await this.run(
      async () => {
        const updated = await this.api.decide(a.id, decision, notes || null);
        this.confirmDialog().nativeElement.close();
        return { updated, message: `Hecho: ${DECISION_LABELS[decision].toLowerCase()}.` };
      },
      () => this.confirmDialog().nativeElement.close(),
    );
  }

  protected startEdit(a: AdminArticleDetail): void {
    this.form.setValue({
      headline: a.headline,
      subheadline: a.subheadline,
      summary: a.summary,
      bodyMarkdown: a.bodyMarkdown,
      context: a.context,
      keyFacts: a.keyFacts.join('\n'),
      notes: '',
    });
    this.editing.set(true);
  }

  protected async saveEdit(): Promise<void> {
    const v = this.form.getRawValue();
    const keyFacts = v.keyFacts
      .split('\n')
      .map((f) => f.trim())
      .filter((f) => f.length > 0);
    await this.run(async () => {
      const updated = await this.api.edit(this.id, {
        headline: v.headline,
        subheadline: v.subheadline,
        summary: v.summary,
        bodyMarkdown: v.bodyMarkdown,
        context: v.context || null,
        keyFacts,
        notes: v.notes || null,
      });
      this.editing.set(false);
      return { updated, message: 'Cambios guardados y anotados en el historial.' };
    });
  }

  protected startVerify(claim: AdminClaim): void {
    this.claimForm.reset({ support: 'supported', sourceItemId: '', quote: '', notes: '' });
    this.verifying.set(claim.id);
  }

  protected async verify(claim: AdminClaim): Promise<void> {
    const v = this.claimForm.getRawValue();
    await this.run(async () => {
      const updated = await this.api.verifyClaim(this.id, claim.id, {
        support: v.support,
        sourceItemId: v.sourceItemId || null,
        quote: v.quote.trim() || null,
        notes: v.notes.trim(),
      });
      this.verifying.set(null);
      return { updated, message: `Afirmación C${claim.position} verificada.` };
    });
  }

  private async run(
    action: () => Promise<{ updated: AdminArticleDetail; message: string }>,
    onError?: () => void,
  ): Promise<void> {
    this.busy.set(true);
    try {
      const { updated, message } = await action();
      this.article.set(updated);
      this.isError.set(false);
      this.message.set(message);
    } catch (error) {
      onError?.();
      this.isError.set(true);
      this.message.set(problemMessage(problemOf(error), 'No se ha podido completar la acción.'));
    } finally {
      this.busy.set(false);
    }
  }
}
