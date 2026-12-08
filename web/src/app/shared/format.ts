import { HttpErrorResponse } from '@angular/common/http';
import { Pipe, PipeTransform } from '@angular/core';
import { ClaimStatus } from '../api/models';

const STATUS_LABELS: Record<ClaimStatus, string> = {
  Submitted: 'Submitted',
  UnderReview: 'Under review',
  InfoRequested: 'Info requested',
  Approved: 'Approved',
  Rejected: 'Rejected',
  Settled: 'Paid',
};

export function statusLabel(status: ClaimStatus): string {
  return STATUS_LABELS[status] ?? status;
}

// "ThirdParty" -> "Third party", "picked_up" -> "Picked up".
export function humanize(value: string): string {
  const spaced = value.replace(/_/g, ' ').replace(/([a-z])([A-Z])/g, '$1 $2').toLowerCase();
  return spaced.charAt(0).toUpperCase() + spaced.slice(1);
}

@Pipe({ name: 'status' })
export class StatusPipe implements PipeTransform {
  transform(status: ClaimStatus): string {
    return statusLabel(status);
  }
}

@Pipe({ name: 'humanize' })
export class HumanizePipe implements PipeTransform {
  transform(value: string | null | undefined): string {
    return value ? humanize(value) : '';
  }
}

export interface ApiError {
  message: string;
  // True for 409s: the claim changed (status or someone else's edit), so reloading it is the way forward.
  conflict: boolean;
}

// Turns an API error (problem details) into a sentence for the screen.
export function describeError(error: unknown): ApiError {
  if (!(error instanceof HttpErrorResponse)) {
    return { message: 'Something went wrong.', conflict: false };
  }
  const body = error.error as { detail?: string; title?: string; code?: string; errors?: Record<string, string[]> } | null;
  switch (error.status) {
    case 0:
      return { message: "Can't reach the API. Is it running?", conflict: false };
    case 400: {
      const fieldErrors = body?.errors ? Object.values(body.errors).flat() : [];
      return { message: fieldErrors.length ? fieldErrors.join(' ') : (body?.detail ?? 'The request is not valid.'), conflict: false };
    }
    case 403:
      return { message: body?.detail ?? "You don't have permission to do that.", conflict: false };
    case 404:
      return { message: body?.detail ?? 'Not found.', conflict: false };
    case 409:
      return {
        message:
          body?.code === 'concurrency_conflict'
            ? 'Someone else changed this claim while you were looking at it.'
            : (body?.detail ?? 'This action is not allowed in the claim’s current state.'),
        conflict: true,
      };
    default:
      return { message: body?.detail ?? body?.title ?? `The API returned an error (${error.status}).`, conflict: false };
  }
}

// A new idempotency key for each new claim form.
export function newIdempotencyKey(): string {
  return crypto.randomUUID();
}
