import { ClaimStatus, ClaimView, UserSummary } from '../api/models';
import { availableActions } from './claim-actions';

const officerB1: UserSummary = { id: 'b1', displayName: 'Officer B1', role: 'Officer', marketCode: 'MKT-B' };
const officerA1: UserSummary = { id: 'a1', displayName: 'Officer A1', role: 'Officer', marketCode: 'MKT-A' };
const claimant: UserSummary = { id: 'c1', displayName: 'Claimant One', role: 'Claimant', marketCode: null };
const manager: UserSummary = { id: 'm1', displayName: 'Manager One', role: 'Manager', marketCode: null };

function claim(status: ClaimStatus, assignedOfficer: UserSummary | null = officerB1): ClaimView {
  return {
    id: 'claim-1', reference: 'CLM-000001', status, line: 'Motor', incidentType: 'Collision', marketCode: 'MKT-B',
    amountClaimed: 1000, currency: 'EUR', submittedAt: '2026-12-01T10:00:00Z', assignedOfficer,
    incidentDate: '2026-11-30', description: 'd', location: 'l', policyNumber: 'P', vehicleRegistration: 'AB1',
    propertyAddress: null, approvedAmount: null, rejection: null, decidedAt: null, settledAt: null, history: [],
  };
}

describe('availableActions', () => {
  it('lets an officer in the claim market pick up a submitted claim, but not an officer elsewhere', () => {
    expect(availableActions(claim('Submitted', null), officerB1)).toEqual(['pickUp']);
    expect(availableActions(claim('Submitted', null), officerA1)).toEqual([]);
  });

  it('gives the assigned officer the actions the lifecycle allows in each status', () => {
    expect(availableActions(claim('UnderReview'), officerB1)).toEqual(['requestInfo', 'reserve', 'approve', 'reject']);
    expect(availableActions(claim('InfoRequested'), officerB1)).toEqual(['reserve', 'reject']);
    expect(availableActions(claim('Approved'), officerB1)).toEqual(['settle']);
    expect(availableActions(claim('Rejected'), officerB1)).toEqual([]);
    expect(availableActions(claim('Settled'), officerB1)).toEqual([]);
  });

  it('gives an officer nothing on a claim assigned to someone else', () => {
    const other: UserSummary = { ...officerB1, id: 'b2' };
    expect(availableActions(claim('UnderReview'), other)).toEqual([]);
  });

  it('lets the claimant reply only while information is requested', () => {
    expect(availableActions(claim('InfoRequested'), claimant)).toEqual(['provideInfo']);
    expect(availableActions(claim('UnderReview'), claimant)).toEqual([]);
  });

  it('lets a manager assign or reassign only open, undecided claims', () => {
    for (const status of ['Submitted', 'UnderReview', 'InfoRequested'] as ClaimStatus[]) {
      expect(availableActions(claim(status), manager)).toEqual(['assign']);
    }
    for (const status of ['Approved', 'Rejected', 'Settled'] as ClaimStatus[]) {
      expect(availableActions(claim(status), manager)).toEqual([]);
    }
  });
});
