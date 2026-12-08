import { HttpClient, HttpHeaders, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, shareReplay } from 'rxjs';
import {
  ClaimSummary,
  ClaimView,
  DevLoginResponse,
  Exposure,
  MarketWorkload,
  OfficerPerformance,
  PagedResult,
  ReferenceData,
  RejectionReason,
  SubmitClaimRequest,
  UserSummary,
} from './models';

// Thin wrapper over the REST API. Requests go to /api on the same origin; the dev server proxies them to the API.
@Injectable({ providedIn: 'root' })
export class ApiService {
  private readonly http = inject(HttpClient);
  private referenceData$?: Observable<ReferenceData>;

  devUsers() {
    return this.http.get<UserSummary[]>('/api/auth/dev-users');
  }

  devLogin(userId: string) {
    return this.http.post<DevLoginResponse>('/api/auth/dev-login', { userId });
  }

  // Reference data doesn't change while the app runs, so it's fetched once.
  referenceData() {
    return (this.referenceData$ ??= this.http.get<ReferenceData>('/api/reference-data').pipe(shareReplay(1)));
  }

  submitClaim(request: SubmitClaimRequest, idempotencyKey: string) {
    return this.http.post<ClaimView>('/api/claims', request, {
      headers: new HttpHeaders({ 'Idempotency-Key': idempotencyKey }),
    });
  }

  myClaims() {
    return this.http.get<ClaimSummary[]>('/api/claims/mine');
  }

  claim(id: string) {
    return this.http.get<ClaimView>(`/api/claims/${id}`);
  }

  queue() {
    return this.http.get<ClaimSummary[]>('/api/claims/queue');
  }

  assigned() {
    return this.http.get<ClaimSummary[]>('/api/claims/assigned');
  }

  searchClaims(filters: { market?: string; status?: string; line?: string; page: number; pageSize: number }) {
    return this.http.get<PagedResult<ClaimSummary>>('/api/claims', { params: params(filters) });
  }

  officers(market?: string) {
    return this.http.get<UserSummary[]>('/api/officers', { params: params({ market }) });
  }

  pickUp(id: string) {
    return this.http.post<ClaimView>(`/api/claims/${id}/pick-up`, null);
  }

  requestInfo(id: string, message: string) {
    return this.http.post<ClaimView>(`/api/claims/${id}/info-requests`, { message });
  }

  provideInfo(id: string, message: string) {
    return this.http.post<ClaimView>(`/api/claims/${id}/info-responses`, { message });
  }

  updateReserve(id: string, amount: number, reason: string) {
    return this.http.post<ClaimView>(`/api/claims/${id}/reserve`, { amount, reason });
  }

  approve(id: string, approvedAmount: number, note: string | null) {
    return this.http.post<ClaimView>(`/api/claims/${id}/approve`, { approvedAmount, note });
  }

  reject(id: string, reasonCode: RejectionReason, note: string) {
    return this.http.post<ClaimView>(`/api/claims/${id}/reject`, { reasonCode, note });
  }

  settle(id: string) {
    return this.http.post<ClaimView>(`/api/claims/${id}/settle`, null);
  }

  assign(id: string, officerId: string) {
    return this.http.post<ClaimView>(`/api/claims/${id}/assign`, { officerId });
  }

  workload(market?: string) {
    return this.http.get<MarketWorkload[]>('/api/insights/workload', { params: params({ market }) });
  }

  performance(filters: { market?: string; from?: string; to?: string }) {
    return this.http.get<OfficerPerformance[]>('/api/insights/performance', { params: params(filters) });
  }

  exposure(filters: { market?: string; line?: string }) {
    return this.http.get<Exposure>('/api/insights/exposure', { params: params(filters) });
  }
}

// Leaves out empty filters so the API applies its defaults.
function params(values: Record<string, string | number | undefined | null>): HttpParams {
  let result = new HttpParams();
  for (const [key, value] of Object.entries(values)) {
    if (value !== undefined && value !== null && value !== '') {
      result = result.set(key, String(value));
    }
  }
  return result;
}
