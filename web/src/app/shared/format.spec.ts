import { HttpErrorResponse } from '@angular/common/http';
import { describeError, humanize } from './format';

describe('describeError', () => {
  it('marks a concurrency conflict so the screen can offer a reload', () => {
    const error = new HttpErrorResponse({ status: 409, error: { code: 'concurrency_conflict', detail: 'x' } });
    expect(describeError(error)).toEqual({ message: 'Someone else changed this claim while you were looking at it.', conflict: true });
  });

  it('shows the API detail for an invalid transition', () => {
    const error = new HttpErrorResponse({ status: 409, error: { code: 'invalid_transition', detail: 'Cannot approve a Submitted claim.' } });
    expect(describeError(error)).toEqual({ message: 'Cannot approve a Submitted claim.', conflict: true });
  });

  it('joins validation messages', () => {
    const error = new HttpErrorResponse({ status: 400, error: { errors: { amount: ['Too big.'], note: ['Required.'] } } });
    expect(describeError(error).message).toBe('Too big. Required.');
  });

  it('explains an unreachable API', () => {
    expect(describeError(new HttpErrorResponse({ status: 0 })).message).toContain("Can't reach the API");
  });
});

describe('humanize', () => {
  it('turns codes into words', () => {
    expect(humanize('ThirdParty')).toBe('Third party');
    expect(humanize('picked_up')).toBe('Picked up');
  });
});
