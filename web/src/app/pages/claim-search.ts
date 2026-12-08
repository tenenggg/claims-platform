import { Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ApiService } from '../api/api.service';
import { CLAIM_STATUSES, ClaimSummary, MarketView } from '../api/models';
import { ClaimTable } from '../shared/claim-table';
import { StatusPipe, describeError } from '../shared/format';

// Managers: every claim across all markets, newest first, with filters and paging.
@Component({
  selector: 'app-claim-search',
  imports: [FormsModule, ClaimTable, StatusPipe],
  template: `
    <h1>All claims</h1>
    <form class="filters" (ngSubmit)="search(1)">
      <label>
        Market
        <select name="market" [(ngModel)]="market">
          <option value="">All</option>
          @for (m of markets(); track m.code) {
            <option [value]="m.code">{{ m.code }}</option>
          }
        </select>
      </label>
      <label>
        Status
        <select name="status" [(ngModel)]="status">
          <option value="">All</option>
          @for (s of statuses; track s) {
            <option [value]="s">{{ s | status }}</option>
          }
        </select>
      </label>
      <label>
        Line
        <select name="line" [(ngModel)]="line">
          <option value="">All</option>
          <option value="Motor">Motor</option>
          <option value="Property">Property</option>
        </select>
      </label>
      <button type="submit">Search</button>
    </form>

    @if (error()) {
      <p class="error">{{ error() }}</p>
    }
    <app-claim-table [claims]="claims()" [showOfficer]="true" emptyText="No claims match these filters." />

    @if (total() > 0) {
      <div class="pager">
        <button type="button" (click)="search(page() - 1)" [disabled]="page() <= 1">Previous</button>
        <span>Page {{ page() }} of {{ pages() }} ({{ total() }} claims)</span>
        <button type="button" (click)="search(page() + 1)" [disabled]="page() >= pages()">Next</button>
      </div>
    }
  `,
})
export class ClaimSearchPage {
  private readonly api = inject(ApiService);
  private static readonly PageSize = 20;

  protected readonly statuses = CLAIM_STATUSES;
  protected readonly markets = signal<MarketView[]>([]);
  protected readonly claims = signal<ClaimSummary[]>([]);
  protected readonly page = signal(1);
  protected readonly total = signal(0);
  protected readonly pages = computed(() => Math.max(1, Math.ceil(this.total() / ClaimSearchPage.PageSize)));
  protected readonly error = signal<string | null>(null);

  protected market = '';
  protected status = '';
  protected line = '';

  constructor() {
    this.api.referenceData().subscribe((data) => this.markets.set(data.markets));
    this.search(1);
  }

  protected search(page: number) {
    this.error.set(null);
    this.api
      .searchClaims({ market: this.market, status: this.status, line: this.line, page, pageSize: ClaimSearchPage.PageSize })
      .subscribe({
        next: (result) => {
          this.claims.set(result.items);
          this.page.set(result.page);
          this.total.set(result.total);
        },
        error: (e) => this.error.set(describeError(e).message),
      });
  }
}
