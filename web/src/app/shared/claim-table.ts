import { CurrencyPipe, DatePipe } from '@angular/common';
import { Component, input, output } from '@angular/core';
import { RouterLink } from '@angular/router';
import { ClaimSummary } from '../api/models';
import { HumanizePipe, StatusPipe } from './format';

// A list of claims. The officer queue adds a "Pick up" button per row.
@Component({
  selector: 'app-claim-table',
  imports: [RouterLink, DatePipe, CurrencyPipe, StatusPipe, HumanizePipe],
  template: `
    @if (claims().length === 0) {
      <p class="empty">{{ emptyText() }}</p>
    } @else {
      <table>
        <thead>
          <tr>
            <th>Reference</th>
            <th>Status</th>
            <th>Line</th>
            <th>Incident</th>
            <th>Market</th>
            <th class="num">Amount claimed</th>
            <th>Submitted</th>
            @if (showOfficer()) {
              <th>Officer</th>
            }
            @if (pickable()) {
              <th></th>
            }
          </tr>
        </thead>
        <tbody>
          @for (claim of claims(); track claim.id) {
            <tr>
              <td><a [routerLink]="['/claims', claim.id]">{{ claim.reference }}</a></td>
              <td><span class="badge" [class]="'badge status-' + claim.status">{{ claim.status | status }}</span></td>
              <td>{{ claim.line }}</td>
              <td>{{ claim.incidentType | humanize }}</td>
              <td>{{ claim.marketCode }}</td>
              <td class="num">{{ claim.amountClaimed | currency: claim.currency }}</td>
              <td>{{ claim.submittedAt | date: 'medium' }}</td>
              @if (showOfficer()) {
                <td>{{ claim.assignedOfficer?.displayName ?? '—' }}</td>
              }
              @if (pickable()) {
                <td><button type="button" (click)="pickUp.emit(claim)">Pick up</button></td>
              }
            </tr>
          }
        </tbody>
      </table>
    }
  `,
})
export class ClaimTable {
  readonly claims = input.required<ClaimSummary[]>();
  readonly emptyText = input('No claims.');
  readonly showOfficer = input(false);
  readonly pickable = input(false);
  readonly pickUp = output<ClaimSummary>();
}
