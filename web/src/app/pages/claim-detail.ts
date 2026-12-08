import { CurrencyPipe, DatePipe } from '@angular/common';
import { Component, computed, inject, input, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Observable } from 'rxjs';
import { ApiService } from '../api/api.service';
import { ClaimView, RejectionReason, UserSummary } from '../api/models';
import { AuthService } from '../auth/auth';
import { HumanizePipe, StatusPipe, describeError } from '../shared/format';
import { ClaimAction, availableActions } from './claim-actions';

// One claim: details, history and the actions this user may take now. Claimants get the claimant view from
// the API (no reserves or internal notes); staff get the full view.
@Component({
  selector: 'app-claim-detail',
  imports: [FormsModule, DatePipe, CurrencyPipe, StatusPipe, HumanizePipe],
  template: `
    @if (error(); as e) {
      <p class="error">
        {{ e.message }}
        @if (e.conflict) {
          <button type="button" class="link" (click)="reload()">Reload the claim</button>
        }
      </p>
    }

    @if (claim(); as c) {
      <div class="page-header">
        <h1>{{ c.reference }}</h1>
        <span class="badge large" [class]="'badge large status-' + c.status">{{ c.status | status }}</span>
      </div>

      <div class="columns">
        <section class="card">
          <h2>Details</h2>
          <dl>
            <dt>Type</dt>
            <dd>{{ c.line }}: {{ c.incidentType | humanize }}</dd>
            <dt>Market</dt>
            <dd>{{ c.marketCode }}</dd>
            <dt>Incident date</dt>
            <dd>{{ c.incidentDate | date: 'mediumDate' }}</dd>
            <dt>Where</dt>
            <dd>{{ c.location }}</dd>
            @if (c.vehicleRegistration) {
              <dt>Vehicle</dt>
              <dd>{{ c.vehicleRegistration }}</dd>
            }
            @if (c.propertyAddress) {
              <dt>Property</dt>
              <dd>{{ c.propertyAddress }}</dd>
            }
            <dt>Policy</dt>
            <dd>{{ c.policyNumber }}</dd>
            <dt>Description</dt>
            <dd class="pre">{{ c.description }}</dd>
            <dt>Amount claimed</dt>
            <dd>{{ c.amountClaimed | currency: c.currency }}</dd>
            @if (c.approvedAmount !== null) {
              <dt>Approved amount</dt>
              <dd>{{ c.approvedAmount | currency: c.currency }}</dd>
            }
            @if (c.rejection) {
              <dt>Rejection reason</dt>
              <dd>
                {{ c.rejection.label }}
                @if (c.rejection.note) {
                  <br /><small>Internal note: {{ c.rejection.note }}</small>
                }
              </dd>
            }
            @if (c.currentReserve !== undefined) {
              <dt>Current reserve</dt>
              <dd>{{ c.currentReserve | currency: c.currency }}</dd>
            }
            @if (c.claimant) {
              <dt>Claimant</dt>
              <dd>{{ c.claimant.displayName }}</dd>
            }
            @if (c.assignedOfficer !== undefined) {
              <dt>Officer</dt>
              <dd>{{ c.assignedOfficer?.displayName ?? 'Not assigned' }}</dd>
            }
            <dt>Submitted</dt>
            <dd>{{ c.submittedAt | date: 'medium' }}</dd>
          </dl>
        </section>

        <section class="card">
          <h2>What you can do</h2>
          @if (actions().length === 0) {
            <p class="hint">Nothing for you to do on this claim right now.</p>
          }

          @if (can('pickUp')) {
            <button type="button" (click)="run(api.pickUp(c.id))" [disabled]="busy()">Pick up this claim</button>
          }

          @if (can('requestInfo')) {
            <form class="form" (ngSubmit)="run(api.requestInfo(c.id, message))">
              <label>Ask the claimant for information <textarea name="message" rows="3" maxlength="2000" [(ngModel)]="message" required></textarea></label>
              <button type="submit" [disabled]="busy() || !message.trim()">Request information</button>
            </form>
          }

          @if (can('provideInfo')) {
            <form class="form" (ngSubmit)="run(api.provideInfo(c.id, message))">
              <label>Your reply <textarea name="message" rows="3" maxlength="2000" [(ngModel)]="message" required></textarea></label>
              <button type="submit" [disabled]="busy() || !message.trim()">Send reply</button>
            </form>
          }

          @if (can('reserve')) {
            <form class="form" (ngSubmit)="run(api.updateReserve(c.id, reserveAmount ?? 0, reserveReason))">
              <label>New reserve ({{ c.currency }}) <input type="number" name="reserveAmount" min="0" step="0.01" [(ngModel)]="reserveAmount" required /></label>
              <label>Reason <input name="reserveReason" maxlength="2000" [(ngModel)]="reserveReason" required /></label>
              <button type="submit" [disabled]="busy() || reserveAmount === null || !reserveReason.trim()">Change reserve</button>
            </form>
          }

          @if (can('approve')) {
            <form class="form" (ngSubmit)="run(api.approve(c.id, approvedAmount ?? 0, approveNote.trim() || null))">
              <label>Approved amount ({{ c.currency }}) <input type="number" name="approvedAmount" min="0.01" [max]="c.amountClaimed" step="0.01" [(ngModel)]="approvedAmount" required /></label>
              <label>Note (optional) <input name="approveNote" maxlength="2000" [(ngModel)]="approveNote" /></label>
              <button type="submit" [disabled]="busy() || !approvedAmount">Approve</button>
            </form>
          }

          @if (can('reject')) {
            <form class="form" (ngSubmit)="run(api.reject(c.id, rejectReason, rejectNote))">
              <label>
                Rejection reason
                <select name="rejectReason" [(ngModel)]="rejectReason">
                  @for (reason of rejectionReasons(); track reason.code) {
                    <option [value]="reason.code">{{ reason.label }}</option>
                  }
                </select>
              </label>
              <label>Internal note (not shown to the claimant) <input name="rejectNote" maxlength="2000" [(ngModel)]="rejectNote" required /></label>
              <button type="submit" class="danger" [disabled]="busy() || !rejectNote.trim()">Reject</button>
            </form>
          }

          @if (can('settle')) {
            <button type="button" (click)="run(api.settle(c.id))" [disabled]="busy()">Mark as paid</button>
          }

          @if (can('assign')) {
            <form class="form" (ngSubmit)="run(api.assign(c.id, officerId))">
              <label>
                {{ c.status === 'Submitted' ? 'Assign to' : 'Reassign to' }}
                <select name="officerId" [(ngModel)]="officerId" required>
                  <option value="" disabled>Choose an officer…</option>
                  @for (officer of officers(); track officer.id) {
                    <option [value]="officer.id" [disabled]="officer.id === c.assignedOfficer?.id">{{ officer.displayName }}</option>
                  }
                </select>
              </label>
              <button type="submit" [disabled]="busy() || !officerId">{{ c.status === 'Submitted' ? 'Assign' : 'Reassign' }}</button>
            </form>
          }
        </section>
      </div>

      <section class="card">
        <h2>History</h2>
        <ol class="timeline">
          @for (entry of c.history; track $index) {
            <li>
              <div>
                <strong>{{ entry.action | humanize }}</strong>
                @if (entry.fromStatus && entry.fromStatus !== entry.toStatus) {
                  <span class="hint">{{ entry.fromStatus | status }} → {{ entry.toStatus | status }}</span>
                }
              </div>
              <div class="hint">{{ entry.actor.displayName }} ({{ entry.actor.role }}) · {{ entry.occurredAt | date: 'medium' }}</div>
              @if (entry.note) {
                <div class="pre">{{ entry.note }}</div>
              }
            </li>
          }
        </ol>
      </section>

      @if (c.reserveChanges?.length) {
        <section class="card">
          <h2>Reserve changes</h2>
          <table>
            <thead>
              <tr><th>When</th><th class="num">From</th><th class="num">To</th><th>Reason</th><th>By</th></tr>
            </thead>
            <tbody>
              @for (change of c.reserveChanges; track $index) {
                <tr>
                  <td>{{ change.occurredAt | date: 'medium' }}</td>
                  <td class="num">{{ change.oldAmount | currency: c.currency }}</td>
                  <td class="num">{{ change.newAmount | currency: c.currency }}</td>
                  <td>{{ change.reason }}</td>
                  <td>{{ change.actor.displayName }}</td>
                </tr>
              }
            </tbody>
          </table>
        </section>
      }
    }
  `,
})
export class ClaimDetailPage {
  protected readonly api = inject(ApiService);
  private readonly auth = inject(AuthService);

  // Bound from the route (:id) by withComponentInputBinding.
  readonly id = input.required<string>();

  protected readonly claim = signal<ClaimView | null>(null);
  protected readonly error = signal<{ message: string; conflict: boolean } | null>(null);
  protected readonly busy = signal(false);
  protected readonly officers = signal<UserSummary[]>([]);
  protected readonly rejectionReasons = signal<{ code: RejectionReason; label: string }[]>([]);

  protected readonly actions = computed(() => {
    const claim = this.claim();
    const user = this.auth.user();
    return claim && user ? availableActions(claim, user) : [];
  });

  // Form fields for the actions.
  protected message = '';
  protected reserveAmount: number | null = null;
  protected reserveReason = '';
  protected approvedAmount: number | null = null;
  protected approveNote = '';
  protected rejectReason: RejectionReason = 'NotCovered';
  protected rejectNote = '';
  protected officerId = '';

  ngOnInit() {
    this.reload();
    if (this.auth.hasRole('Officer', 'Manager')) {
      this.api.referenceData().subscribe((data) => this.rejectionReasons.set(data.rejectionReasons));
    }
  }

  protected can(action: ClaimAction) {
    return this.actions().includes(action);
  }

  protected reload() {
    this.error.set(null);
    this.api.claim(this.id()).subscribe({
      next: (claim) => this.show(claim),
      error: (e) => this.error.set(describeError(e)),
    });
  }

  // Runs an action; the API answers with the updated claim.
  protected run(request: Observable<ClaimView>) {
    this.busy.set(true);
    this.error.set(null);
    request.subscribe({
      next: (claim) => {
        this.busy.set(false);
        this.resetForms();
        this.show(claim);
      },
      error: (e) => {
        this.busy.set(false);
        this.error.set(describeError(e));
      },
    });
  }

  private show(claim: ClaimView) {
    this.claim.set(claim);
    if (this.approvedAmount === null) {
      this.approvedAmount = claim.currentReserve ?? claim.amountClaimed;
    }
    if (this.can('assign') && this.officers().length === 0) {
      this.api.officers(claim.marketCode).subscribe((officers) => this.officers.set(officers));
    }
  }

  private resetForms() {
    this.message = '';
    this.reserveAmount = null;
    this.reserveReason = '';
    this.approvedAmount = null;
    this.approveNote = '';
    this.rejectNote = '';
    this.officerId = '';
  }
}
