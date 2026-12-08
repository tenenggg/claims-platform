import { ClaimView, UserSummary } from '../api/models';

export type ClaimAction = 'pickUp' | 'requestInfo' | 'provideInfo' | 'reserve' | 'approve' | 'reject' | 'settle' | 'assign';

// Which buttons to show for this user on this claim. It mirrors the API's lifecycle table and permission
// rules (docs/ARCHITECTURE.md) so the screen doesn't offer actions the API would refuse. The API still
// decides: if the claim changed in the meantime, it answers 409 and the screen offers a reload.
export function availableActions(claim: ClaimView, user: UserSummary): ClaimAction[] {
  switch (user.role) {
    case 'Claimant':
      return claim.status === 'InfoRequested' ? ['provideInfo'] : [];

    case 'Manager':
      return ['Submitted', 'UnderReview', 'InfoRequested'].includes(claim.status) ? ['assign'] : [];

    case 'Officer': {
      if (claim.status === 'Submitted') {
        return claim.marketCode === user.marketCode ? ['pickUp'] : [];
      }
      if (claim.assignedOfficer?.id !== user.id) {
        return [];
      }
      switch (claim.status) {
        case 'UnderReview':
          return ['requestInfo', 'reserve', 'approve', 'reject'];
        case 'InfoRequested':
          return ['reserve', 'reject'];
        case 'Approved':
          return ['settle'];
        default:
          return [];
      }
    }
  }
}
