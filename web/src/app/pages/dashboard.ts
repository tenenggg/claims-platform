import { CurrencyPipe, DecimalPipe } from '@angular/common';
import { Component, DestroyRef, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { forkJoin, of } from 'rxjs';
import { ApiService } from '../api/api.service';
import { ClaimStatus, Exposure, MarketView, MarketWorkload, OfficerPerformance } from '../api/models';
import { AuthService } from '../auth/auth';
import { StatusPipe, describeError } from '../shared/format';

const OPEN_STATUSES: ClaimStatus[] = ['Submitted', 'UnderReview', 'InfoRequested', 'Approved'];
const REFRESH_MS = 15_000;

function isoDate(date: Date): string {
  return date.toISOString().slice(0, 10);
}

// Workload and performance for officers (their own market) and managers (any market); exposure for managers only.
// The data comes from the Kafka-fed insights tables, so it can be a moment behind; the page refreshes every 15 seconds.
@Component({
  selector: 'app-dashboard',
  imports: [FormsModule, CurrencyPipe, DecimalPipe, StatusPipe],
  template: `
    <div class="page-header">
      <h1>{{ isManager ? 'Dashboard' : 'My market' }}</h1>
      <span class="hint">Refreshes every 15 seconds@if (updatedAt()) {; last updated {{ updatedAt() }}}</span>
    </div>

    <form class="filters" (ngSubmit)="load()">
      @if (isManager) {
        <label>
          Market
          <select name="market" [(ngModel)]="market" (ngModelChange)="load()">
            <option value="">All markets</option>
            @for (m of markets(); track m.code) {
              <option [value]="m.code">{{ m.code }} ({{ m.currency }})</option>
            }
          </select>
        </label>
      }
      <label>Performance from <input type="date" name="from" [(ngModel)]="from" /></label>
      <label>to <input type="date" name="to" [(ngModel)]="to" /></label>
      <button type="submit">Update</button>
    </form>

    @if (error()) {
      <p class="error">{{ error() }}</p>
    }

    @if (exposure(); as exp) {
      <section class="card">
        <h2>Outstanding exposure</h2>
        <p class="hint">Open claims and their current reserves. Totals are per currency; there is no currency conversion.</p>
        <div class="totals">
          @for (total of exp.totalsByCurrency; track total.currency) {
            <div class="total">
              <span class="hint">{{ total.currency }}</span>
              <strong>{{ total.reserveTotal | currency: total.currency }}</strong>
            </div>
          } @empty {
            <p class="empty">No open claims.</p>
          }
        </div>
        @if (exp.items.length) {
          <table>
            <thead>
              <tr><th>Market</th><th>Line</th><th>Status</th><th class="num">Claims</th><th class="num">Reserve</th></tr>
            </thead>
            <tbody>
              @for (row of exp.items; track $index) {
                <tr>
                  <td>{{ row.marketCode }}</td>
                  <td>{{ row.line }}</td>
                  <td>{{ row.status | status }}</td>
                  <td class="num">{{ row.claimCount }}</td>
                  <td class="num">{{ row.reserveTotal | currency: row.currency }}</td>
                </tr>
              }
            </tbody>
          </table>
        }
      </section>
    }

    <section class="card">
      <h2>Workload</h2>
      <p class="hint">Open claims per officer, by status.</p>
      <table>
        <thead>
          <tr>
            <th>Market</th>
            <th>Officer</th>
            @for (s of openStatuses; track s) {
              <th class="num">{{ s | status }}</th>
            }
            <th class="num">Total open</th>
          </tr>
        </thead>
        <tbody>
          @for (m of workload(); track m.marketCode) {
            <tr class="subtle">
              <td>{{ m.marketCode }}</td>
              <td><em>Unassigned</em></td>
              <td class="num">{{ m.unassignedCount }}</td>
              <td class="num" colspan="3"></td>
              <td class="num">{{ m.unassignedCount }}</td>
            </tr>
            @for (o of m.officers; track o.officer.id) {
              <tr>
                <td>{{ m.marketCode }}</td>
                <td>{{ o.officer.displayName }}</td>
                @for (s of openStatuses; track s) {
                  <td class="num">{{ o.openByStatus[s] ?? 0 }}</td>
                }
                <td class="num">{{ totalOpen(o.openByStatus) }}</td>
              </tr>
            }
          }
        </tbody>
      </table>
    </section>

    <section class="card">
      <h2>Performance</h2>
      <p class="hint">From {{ from }} to {{ to }} (UTC dates). Closed means rejected or paid.</p>
      <table>
        <thead>
          <tr>
            <th>Officer</th><th>Market</th><th class="num">Closed</th><th class="num">Approved</th><th class="num">Rejected</th>
            <th class="num">Avg days to decision</th>
          </tr>
        </thead>
        <tbody>
          @for (p of performance(); track p.officer.id) {
            <tr>
              <td>{{ p.officer.displayName }}</td>
              <td>{{ p.marketCode }}</td>
              <td class="num">{{ p.closedCount }}</td>
              <td class="num">{{ p.approvedCount }}</td>
              <td class="num">{{ p.rejectedCount }}</td>
              <td class="num">{{ p.avgDaysToDecision === null ? '—' : (p.avgDaysToDecision | number: '1.1-2') }}</td>
            </tr>
          }
        </tbody>
      </table>
    </section>
  `,
})
export class DashboardPage {
  private readonly api = inject(ApiService);
  protected readonly isManager = inject(AuthService).hasRole('Manager');
  protected readonly openStatuses = OPEN_STATUSES;

  protected readonly markets = signal<MarketView[]>([]);
  protected readonly workload = signal<MarketWorkload[]>([]);
  protected readonly performance = signal<OfficerPerformance[]>([]);
  protected readonly exposure = signal<Exposure | null>(null);
  protected readonly error = signal<string | null>(null);
  protected readonly updatedAt = signal<string | null>(null);

  // Officers always see their own market: the API defaults to it, so no market is sent.
  protected market = '';
  protected to = isoDate(new Date());
  protected from = isoDate(new Date(Date.now() - 29 * 24 * 3600 * 1000));

  constructor() {
    if (this.isManager) {
      this.api.referenceData().subscribe((data) => this.markets.set(data.markets));
    }
    this.load();
    const timer = setInterval(() => this.load(), REFRESH_MS);
    inject(DestroyRef).onDestroy(() => clearInterval(timer));
  }

  protected load() {
    const market = this.market || undefined;
    forkJoin({
      workload: this.api.workload(market),
      performance: this.api.performance({ market, from: this.from, to: this.to }),
      exposure: this.isManager ? this.api.exposure({ market }) : of(null),
    }).subscribe({
      next: (result) => {
        this.error.set(null);
        this.workload.set(result.workload);
        this.performance.set(result.performance);
        this.exposure.set(result.exposure);
        this.updatedAt.set(new Date().toLocaleTimeString());
      },
      error: (e) => this.error.set(describeError(e).message),
    });
  }

  protected totalOpen(byStatus: Partial<Record<ClaimStatus, number>>): number {
    return Object.values(byStatus).reduce((sum, n) => sum + (n ?? 0), 0);
  }
}
