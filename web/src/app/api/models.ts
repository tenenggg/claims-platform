// Shapes of the API's JSON, as described in docs/ARCHITECTURE.md (API contract).

export type Role = 'Claimant' | 'Officer' | 'Manager';
export type ClaimStatus = 'Submitted' | 'UnderReview' | 'InfoRequested' | 'Approved' | 'Rejected' | 'Settled';
export type ClaimLine = 'Motor' | 'Property';
export type IncidentType = 'Collision' | 'Theft' | 'Glass' | 'ThirdParty' | 'Fire' | 'Water' | 'Storm';
export type RejectionReason = 'NotCovered' | 'InsufficientEvidence' | 'Duplicate' | 'LateNotification' | 'Other';

export const CLAIM_STATUSES: ClaimStatus[] = ['Submitted', 'UnderReview', 'InfoRequested', 'Approved', 'Rejected', 'Settled'];

export interface UserSummary {
  id: string;
  displayName: string;
  role: Role;
  marketCode: string | null;
}

export interface DevLoginResponse {
  token: string;
  user: UserSummary;
}

export interface MarketView {
  code: string;
  name: string;
  currency: string;
}

export interface ReferenceData {
  markets: MarketView[];
  lines: ClaimLine[];
  incidentTypes: Record<ClaimLine, IncidentType[]>;
  rejectionReasons: { code: RejectionReason; label: string }[];
}

export interface ClaimSummary {
  id: string;
  reference: string;
  status: ClaimStatus;
  line: ClaimLine;
  incidentType: IncidentType;
  marketCode: string;
  amountClaimed: number;
  currency: string;
  submittedAt: string;
  assignedOfficer?: UserSummary | null;
}

export interface HistoryEntry {
  fromStatus: ClaimStatus | null;
  toStatus: ClaimStatus;
  action: string;
  actor: { displayName: string; role: Role };
  note: string | null;
  occurredAt: string;
}

export interface ReserveChange {
  oldAmount: number;
  newAmount: number;
  reason: string;
  actor: { displayName: string; role: Role };
  occurredAt: string;
}

// The claimant and staff views share these fields; staff-only fields are optional.
export interface ClaimView extends ClaimSummary {
  incidentDate: string;
  description: string;
  location: string;
  policyNumber: string;
  vehicleRegistration: string | null;
  propertyAddress: string | null;
  approvedAmount: number | null;
  rejection: { reasonCode: RejectionReason; label: string; note?: string | null } | null;
  decidedAt: string | null;
  settledAt: string | null;
  history: HistoryEntry[];
  claimant?: UserSummary;
  currentReserve?: number;
  reserveChanges?: ReserveChange[];
}

export interface SubmitClaimRequest {
  marketCode: string;
  line: ClaimLine;
  incidentType: IncidentType;
  incidentDate: string;
  description: string;
  location: string;
  amountClaimed: number;
  policyNumber: string;
  vehicleRegistration: string | null;
  propertyAddress: string | null;
}

export interface PagedResult<T> {
  items: T[];
  page: number;
  pageSize: number;
  total: number;
}

export interface MarketWorkload {
  marketCode: string;
  unassignedCount: number;
  officers: { officer: UserSummary; openByStatus: Partial<Record<ClaimStatus, number>> }[];
}

export interface OfficerPerformance {
  officer: UserSummary;
  marketCode: string;
  closedCount: number;
  approvedCount: number;
  rejectedCount: number;
  avgDaysToDecision: number | null;
}

export interface Exposure {
  items: { marketCode: string; currency: string; line: ClaimLine; status: ClaimStatus; claimCount: number; reserveTotal: number }[];
  totalsByCurrency: { currency: string; reserveTotal: number }[];
}
