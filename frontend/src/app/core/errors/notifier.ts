import { inject, Injectable } from '@angular/core';
import { MatSnackBar } from '@angular/material/snack-bar';

/** Non-blocking user feedback (snackbar). */
@Injectable({ providedIn: 'root' })
export class Notifier {
  private readonly snackBar = inject(MatSnackBar);

  error(message: string, traceId?: string): void {
    const text = traceId ? `${message} (ref: ${traceId.slice(0, 8)})` : message;
    this.snackBar.open(text, 'Dismiss', { duration: 8000, politeness: 'assertive' });
  }
}
