import { Component, inject, signal } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { Observable } from 'rxjs';
import { ApiService } from '../api/api.service';
import { ClaimSummary } from '../api/models';
import { ClaimTable } from '../shared/claim-table';
import { describeError } from '../shared/format';

// Loads a list of claims and keeps loading and error state.
abstract class ClaimListBase {
  protected readonly api = inject(ApiService);
  protected readonly claims = signal<ClaimSummary[]>([]);
  protected readonly loaded = signal(false);
  protected readonly error = signal<string | null>(null);

  protected abstract load(): Observable<ClaimSummary[]>;

  protected refresh() {
    this.load().subscribe({
      next: (claims) => {
        this.claims.set(claims);
        this.loaded.set(true);
      },
      error: (e) => this.error.set(describeError(e).message),
    });
  }
}

@Component({
  selector: 'app-my-claims',
  imports: [ClaimTable, RouterLink],
  template: `
    <div class="page-header">
      <h1>My claims</h1>
      <a class="button" routerLink="/claims/new">Report a claim</a>
    </div>
    @if (error()) {
      <p class="error">{{ error() }}</p>
    }
    @if (loaded()) {
      <app-claim-table [claims]="claims()" emptyText="You haven't reported any claims yet." />
    }
  `,
})
export class MyClaimsPage extends ClaimListBase {
  constructor() {
    super();
    this.refresh();
  }

  protected load() {
    return this.api.myClaims();
  }
}

@Component({
  selector: 'app-queue',
  imports: [ClaimTable],
  template: `
    <h1>Queue</h1>
    <p class="hint">New claims in your market that nobody has picked up yet, oldest first.</p>
    @if (error()) {
      <p class="error">{{ error() }}</p>
    }
    @if (loaded()) {
      <app-claim-table [claims]="claims()" [pickable]="true" emptyText="The queue is empty." (pickUp)="pickUp($event)" />
    }
  `,
})
export class QueuePage extends ClaimListBase {
  private readonly router = inject(Router);

  constructor() {
    super();
    this.refresh();
  }

  protected load() {
    return this.api.queue();
  }

  protected pickUp(claim: ClaimSummary) {
    this.error.set(null);
    this.api.pickUp(claim.id).subscribe({
      next: () => void this.router.navigate(['/claims', claim.id]),
      error: (e) => {
        // Most likely someone else picked it up first; show why and refresh the queue.
        this.error.set(describeError(e).message);
        this.refresh();
      },
    });
  }
}

@Component({
  selector: 'app-assigned',
  imports: [ClaimTable],
  template: `
    <h1>Assigned to me</h1>
    <p class="hint">Your open claims.</p>
    @if (error()) {
      <p class="error">{{ error() }}</p>
    }
    @if (loaded()) {
      <app-claim-table [claims]="claims()" emptyText="You have no open claims." />
    }
  `,
})
export class AssignedPage extends ClaimListBase {
  constructor() {
    super();
    this.refresh();
  }

  protected load() {
    return this.api.assigned();
  }
}
