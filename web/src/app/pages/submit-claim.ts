import { Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { ApiService } from '../api/api.service';
import { ClaimLine, IncidentType, ReferenceData, SubmitClaimRequest } from '../api/models';
import { HumanizePipe, describeError, newIdempotencyKey } from '../shared/format';

export interface ClaimForm {
  marketCode: string;
  line: ClaimLine;
  incidentType: IncidentType | '';
  incidentDate: string;
  description: string;
  location: string;
  amountClaimed: number | null;
  policyNumber: string;
  vehicleRegistration: string;
  propertyAddress: string;
}

// Checks done in the browser for quick feedback. The API checks everything again (including dates in the
// market's time zone), and its messages are shown if it disagrees.
export function validateClaimForm(form: ClaimForm, incidentTypes: IncidentType[]): string[] {
  const problems: string[] = [];
  if (!form.marketCode) problems.push('Choose a market.');
  if (!form.incidentType || !incidentTypes.includes(form.incidentType)) problems.push('Choose what happened.');
  if (!form.incidentDate) problems.push('Enter the date of the incident.');
  if (!form.description.trim()) problems.push('Describe what happened.');
  if (!form.location.trim()) problems.push('Enter where it happened.');
  if (form.amountClaimed === null || !(form.amountClaimed > 0)) problems.push('Enter an amount greater than zero.');
  if (!form.policyNumber.trim()) problems.push('Enter your policy number.');
  if (form.line === 'Motor' && !form.vehicleRegistration.trim()) problems.push('Enter the vehicle registration.');
  if (form.line === 'Property' && !form.propertyAddress.trim()) problems.push('Enter the property address.');
  return problems;
}

// Only the field for the chosen line is sent (the API ignores the other one anyway).
export function toRequest(form: ClaimForm): SubmitClaimRequest {
  return {
    marketCode: form.marketCode,
    line: form.line,
    incidentType: form.incidentType as IncidentType,
    incidentDate: form.incidentDate,
    description: form.description.trim(),
    location: form.location.trim(),
    amountClaimed: form.amountClaimed ?? 0,
    policyNumber: form.policyNumber.trim(),
    vehicleRegistration: form.line === 'Motor' ? form.vehicleRegistration.trim() : null,
    propertyAddress: form.line === 'Property' ? form.propertyAddress.trim() : null,
  };
}

@Component({
  selector: 'app-submit-claim',
  imports: [FormsModule, RouterLink, HumanizePipe],
  template: `
    <h1>Report a claim</h1>
    @if (reference(); as ref) {
      <form class="card form" (ngSubmit)="submit()">
        <label>
          Market
          <select name="marketCode" [(ngModel)]="form.marketCode" required>
            <option value="" disabled>Choose…</option>
            @for (market of ref.markets; track market.code) {
              <option [value]="market.code">{{ market.name }} ({{ market.currency }})</option>
            }
          </select>
        </label>

        <fieldset>
          <legend>Type of claim</legend>
          @for (option of ref.lines; track option) {
            <label class="inline">
              <input type="radio" name="line" [value]="option" [ngModel]="line()" (ngModelChange)="setLine($event)" />
              {{ option }}
            </label>
          }
        </fieldset>

        <label>
          What happened
          <select name="incidentType" [(ngModel)]="form.incidentType" required>
            <option value="" disabled>Choose…</option>
            @for (type of incidentTypes(); track type) {
              <option [value]="type">{{ type | humanize }}</option>
            }
          </select>
        </label>

        <label>
          Date of incident
          <input type="date" name="incidentDate" [(ngModel)]="form.incidentDate" required />
        </label>

        <label>
          Description
          <textarea name="description" rows="4" maxlength="2000" [(ngModel)]="form.description" required></textarea>
        </label>

        <label>
          Where it happened
          <input name="location" maxlength="200" [(ngModel)]="form.location" required />
        </label>

        <label>
          Amount claimed{{ currency() ? ' (' + currency() + ')' : '' }}
          <input type="number" name="amountClaimed" min="0.01" step="0.01" [(ngModel)]="form.amountClaimed" required />
        </label>

        <label>
          Policy number
          <input name="policyNumber" maxlength="50" [(ngModel)]="form.policyNumber" required />
        </label>

        @if (line() === 'Motor') {
          <label>
            Vehicle registration
            <input name="vehicleRegistration" maxlength="20" [(ngModel)]="form.vehicleRegistration" required />
          </label>
        } @else {
          <label>
            Property address
            <input name="propertyAddress" maxlength="200" [(ngModel)]="form.propertyAddress" required />
          </label>
        }

        @if (problems().length) {
          <ul class="error">
            @for (problem of problems(); track problem) {
              <li>{{ problem }}</li>
            }
          </ul>
        }

        <div class="actions">
          <button type="submit" [disabled]="busy()">{{ busy() ? 'Submitting…' : 'Submit claim' }}</button>
          <a routerLink="/my-claims">Cancel</a>
        </div>
      </form>
    } @else if (problems().length) {
      <p class="error">{{ problems()[0] }}</p>
    }
  `,
})
export class SubmitClaimPage {
  private readonly api = inject(ApiService);
  private readonly router = inject(Router);

  protected readonly reference = signal<ReferenceData | null>(null);
  protected readonly line = signal<ClaimLine>('Motor');
  protected readonly busy = signal(false);
  protected readonly problems = signal<string[]>([]);

  protected readonly form: ClaimForm = {
    marketCode: '',
    line: 'Motor',
    incidentType: '',
    incidentDate: '',
    description: '',
    location: '',
    amountClaimed: null,
    policyNumber: '',
    vehicleRegistration: '',
    propertyAddress: '',
  };

  // One key per form: if the first submit's response is lost and the user presses Submit again,
  // the API returns the same claim instead of creating a second one.
  private readonly idempotencyKey = newIdempotencyKey();

  protected readonly incidentTypes = computed(() => this.reference()?.incidentTypes[this.line()] ?? []);

  protected currency(): string {
    return this.reference()?.markets.find((m) => m.code === this.form.marketCode)?.currency ?? '';
  }

  constructor() {
    this.api.referenceData().subscribe({
      next: (data) => this.reference.set(data),
      error: (e) => this.problems.set([describeError(e).message]),
    });
  }

  protected setLine(line: ClaimLine) {
    this.line.set(line);
    this.form.line = line;
    if (this.form.incidentType && !this.incidentTypes().includes(this.form.incidentType)) {
      this.form.incidentType = '';
    }
  }

  protected submit() {
    const problems = validateClaimForm(this.form, this.incidentTypes());
    this.problems.set(problems);
    if (problems.length) {
      return;
    }

    this.busy.set(true);
    this.api.submitClaim(toRequest(this.form), this.idempotencyKey).subscribe({
      next: (claim) => void this.router.navigate(['/claims', claim.id]),
      error: (e) => {
        this.busy.set(false);
        this.problems.set([describeError(e).message]);
      },
    });
  }
}
