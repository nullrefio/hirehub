import { Injectable, signal } from '@angular/core';

export interface ConfirmOptions {
  title: string;
  message: string;
  /** Label of the confirming button. Defaults to "Confirm". */
  confirmLabel?: string;
  /** Label of the cancelling button. Defaults to "Cancel". */
  cancelLabel?: string;
  /** Styles the confirm button as dangerous (red). Use for anything that deletes data. */
  destructive?: boolean;
}

export interface PendingConfirm {
  options: Required<ConfirmOptions>;
  resolve: (result: boolean) => void;
}

/**
 * App-wide confirmation prompt. Every delete/remove action in the app must go through
 * `confirmDelete()` (or `confirm()` for other destructive actions) and only proceed when the
 * returned promise resolves `true`. `ConfirmDialogComponent` (rendered once in `AppComponent`)
 * renders the pending request on top of `app-modal`.
 */
@Injectable({ providedIn: 'root' })
export class ConfirmService {
  private readonly pendingSignal = signal<PendingConfirm | null>(null);
  readonly pending = this.pendingSignal.asReadonly();

  /** Resolves `true` when the user confirms, `false` on Cancel, Escape or the close button. */
  confirm(options: ConfirmOptions): Promise<boolean> {
    // Only one prompt at a time: a newer request cancels an unanswered older one.
    this.resolve(false);
    return new Promise<boolean>((resolve) => {
      this.pendingSignal.set({
        options: {
          confirmLabel: 'Confirm',
          cancelLabel: 'Cancel',
          destructive: false,
          ...options,
        },
        resolve,
      });
    });
  }

  /**
   * Standard delete prompt. `subject` is a short noun phrase, e.g. `field "Salary"`.
   * `detail` is appended to the default "This can't be undone." sentence.
   */
  confirmDelete(subject: string, detail?: string): Promise<boolean> {
    return this.confirm({
      title: `Delete ${subject}?`,
      message: detail ? `${detail} This can't be undone.` : `This will permanently delete ${subject}. This can't be undone.`,
      confirmLabel: 'Delete',
      destructive: true,
    });
  }

  /** Called by the dialog component; settles and clears the pending request. */
  resolve(result: boolean): void {
    const current = this.pendingSignal();
    if (!current) {
      return;
    }
    this.pendingSignal.set(null);
    current.resolve(result);
  }
}
