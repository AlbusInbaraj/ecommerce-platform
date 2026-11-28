import { HttpInterceptorFn } from '@angular/common/http';

/** Adds an X-Correlation-Id to every API request so one user action can be followed across services. */
export const correlationIdInterceptor: HttpInterceptorFn = (req, next) =>
  req.headers.has('X-Correlation-Id')
    ? next(req)
    : next(req.clone({ setHeaders: { 'X-Correlation-Id': crypto.randomUUID() } }));
