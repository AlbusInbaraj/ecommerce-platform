import { HttpErrorResponse } from '@angular/common/http';
import { toAppError } from './app-error';

describe('toAppError', () => {
  it('maps RFC 9457 problem details', () => {
    const error = new HttpErrorResponse({
      status: 400,
      error: { title: 'Invalid', code: 'common.validation_failed', traceId: 't-1', errors: { name: ['Required'] } },
    });

    expect(toAppError(error)).toEqual({
      status: 400,
      code: 'common.validation_failed',
      title: 'Invalid',
      fieldErrors: { name: ['Required'] },
      traceId: 't-1',
    });
  });

  it('describes network failures', () => {
    const appError = toAppError(new HttpErrorResponse({ status: 0 }));
    expect(appError.code).toBe('common.network_error');
    expect(appError.title).toContain('Cannot reach the server');
  });
});
