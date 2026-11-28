import { HttpErrorResponse } from '@angular/common/http';

/** Normalised API error (from RFC 9457 Problem Details), used by components and the notifier. */
export interface AppError {
  status: number;
  code: string;
  title: string;
  fieldErrors: Record<string, string[]>;
  traceId?: string;
}

interface ProblemDetails {
  title?: string;
  status?: number;
  code?: string;
  traceId?: string;
  errors?: Record<string, string[]>;
}

export function toAppError(error: HttpErrorResponse): AppError {
  const problem: ProblemDetails = typeof error.error === 'object' && error.error ? error.error : {};
  return {
    status: error.status,
    code: problem.code ?? (error.status === 0 ? 'common.network_error' : 'common.unknown_error'),
    title:
      problem.title ??
      (error.status === 0 ? 'Cannot reach the server. Check your connection.' : 'Something went wrong.'),
    fieldErrors: problem.errors ?? {},
    traceId: problem.traceId,
  };
}
