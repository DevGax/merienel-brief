import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';

import { AdminApi } from './admin-api';
import { AiStatus, dateTime, usd } from './admin.models';

/** Estado de la IA: gasto frente a presupuesto, llamadas por operación y últimos errores. */
@Component({
  selector: 'mb-admin-ai',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <h1>IA</h1>
    <p class="meta">
      La API no habla con el proveedor: este estado sale de los registros de uso que deja el Worker.
    </p>
    @if (status(); as s) {
      <div class="cards">
        <section class="card" aria-labelledby="ai-today">
          <h2 id="ai-today" class="meta">Gasto de hoy</h2>
          <p class="figure">{{ money(s.spentTodayUsd) }}</p>
          <p class="meta">Presupuesto diario {{ money(s.dailyBudgetUsd) }}</p>
          <meter
            min="0"
            [max]="s.dailyBudgetUsd || 1"
            [value]="s.spentTodayUsd"
            [attr.aria-label]="'Gasto diario'"
          ></meter>
        </section>
        <section class="card" aria-labelledby="ai-month">
          <h2 id="ai-month" class="meta">Gasto del mes</h2>
          <p class="figure">{{ money(s.spentMonthUsd) }}</p>
          <p class="meta">Presupuesto mensual {{ money(s.monthlyBudgetUsd) }}</p>
          <meter
            min="0"
            [max]="s.monthlyBudgetUsd || 1"
            [value]="s.spentMonthUsd"
            [attr.aria-label]="'Gasto mensual'"
          ></meter>
        </section>
        <section class="card" aria-labelledby="ai-calls">
          <h2 id="ai-calls" class="meta">Llamadas hoy</h2>
          <p class="figure">{{ s.callsToday }}</p>
          <p class="meta">
            {{ s.failuresToday }} con error · {{ s.budgetRefusalsToday }} frenadas por presupuesto
          </p>
        </section>
        <section class="card" aria-labelledby="ai-last">
          <h2 id="ai-last" class="meta">Última llamada</h2>
          <p class="figure">{{ s.lastOutcome ?? '—' }}</p>
          <p class="meta">{{ when(s.lastCallAt) }}</p>
        </section>
      </div>

      <h2>Hoy por operación</h2>
      <div
        class="table-scroll"
        role="region"
        aria-label="Tabla de llamadas por operación"
        tabindex="0"
      >
        <table class="desk-table">
          <thead>
            <tr>
              <th scope="col">Operación</th>
              <th scope="col" class="num">Llamadas</th>
              <th scope="col" class="num">Con error</th>
              <th scope="col" class="num">Coste</th>
            </tr>
          </thead>
          <tbody>
            @for (o of s.todayByOperation; track o.operation) {
              <tr>
                <th scope="row">{{ o.operation }}</th>
                <td class="num">{{ o.calls }}</td>
                <td class="num">{{ o.failures }}</td>
                <td class="num">{{ money(o.costUsd) }}</td>
              </tr>
            } @empty {
              <tr>
                <td colspan="4">Sin llamadas hoy.</td>
              </tr>
            }
          </tbody>
        </table>
      </div>

      <h2>Últimos errores</h2>
      <div class="table-scroll" role="region" aria-label="Tabla de últimos errores" tabindex="0">
        <table class="desk-table">
          <thead>
            <tr>
              <th scope="col">Cuándo</th>
              <th scope="col">Operación</th>
              <th scope="col">Resultado</th>
              <th scope="col">Código</th>
              <th scope="col">Modelo</th>
            </tr>
          </thead>
          <tbody>
            @for (e of s.recentErrors; track $index) {
              <tr>
                <td>{{ when(e.at) }}</td>
                <td>{{ e.operation }}</td>
                <td>{{ e.outcome }}</td>
                <td>{{ e.errorCode || '—' }}</td>
                <td>{{ e.model }}</td>
              </tr>
            } @empty {
              <tr>
                <td colspan="5">Sin errores recientes.</td>
              </tr>
            }
          </tbody>
        </table>
      </div>
    } @else if (failed()) {
      <p role="alert">No se ha podido cargar el estado de la IA.</p>
    } @else {
      <p role="status">Cargando…</p>
    }
  `,
  styles: `
    meter {
      inline-size: 100%;
    }
  `,
})
export class AiPage {
  private readonly api = inject(AdminApi);
  protected readonly money = usd;
  protected readonly when = dateTime;
  protected readonly status = signal<AiStatus | null>(null);
  protected readonly failed = signal(false);

  constructor() {
    this.api.aiStatus().then(
      (s) => this.status.set(s),
      () => this.failed.set(true),
    );
  }
}
