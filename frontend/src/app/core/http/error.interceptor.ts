import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { catchError, throwError } from 'rxjs';
import { toAppError } from '../errors/app-error';
import { Notifier } from '../errors/notifier';

/**
 * Converts Problem Details into AppError. Server and network failures are announced globally;
 * 4xx errors are left to the calling component (forms show field errors inline).
 */
export const errorInterceptor: HttpInterceptorFn = (req, next) => {
  const notifier = inject(Notifier);
  return next(req).pipe(
    catchError((error: unknown) => {
      if (!(error instanceof HttpErrorResponse)) {
        return throwError(() => error);
      }
      const appError = toAppError(error);
      if (appError.status === 0 || appError.status >= 500) {
        notifier.error(appError.title, appError.traceId);
      }
      return throwError(() => appError);
    }),
  );
};
