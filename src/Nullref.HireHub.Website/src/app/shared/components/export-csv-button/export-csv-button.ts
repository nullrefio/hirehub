import { Component, Injector, computed, inject, input, signal } from '@angular/core';
import { ToastService } from '../../notifications/toast.service';
import { CsvExportService } from '../../services/csv-export.service';
import { ExportParams } from '../../utils/csv-export';
import { extractServerErrorMessage } from '../../utils/http-error';
import { ButtonComponent } from '../button/button';
import { IconComponent } from '../icon/icon';

/**
 * Chunk 59c: the "Export" button of a list, grid or analytics table. It asks the API for the same rows the screen shows (`path` and `params`; give a function for params that depend on the
 * moment of the click) and saves the file; the server decides what the viewer may see (rates, confidential jobs, small-N withholding) and records the export in the audit log. While it runs the
 * button says "Exporting…" and ignores another click; a failure is a toast with the server's reason. `subject` names what is exported for screen readers ("Export CSV of the funnel table" is the accessible name), so
 * several buttons on one page can be told apart.
 */
@Component({
  selector: 'app-export-csv-button',
  standalone: true,
  imports: [ButtonComponent, IconComponent],
  templateUrl: './export-csv-button.html',
  styleUrl: './export-csv-button.scss',
})
export class ExportCsvButtonComponent {
  /** API path relative to the base, e.g. `/analytics/export`. */
  readonly path = input.required<string>();
  /** The query to send, or a function that builds it when the button is pressed. */
  readonly params = input<ExportParams | (() => ExportParams)>({});
  /** The base of the file name used when the response does not name one, e.g. `candidates`. */
  readonly fileBase = input.required<string>();
  /** What is exported, in words, for the accessible name. */
  readonly subject = input('this table');
  readonly disabled = input(false);
  readonly label = input('Export');

  // Looked up when the button is pressed, not when it is drawn, so a page that only shows the button does not need the HTTP client until someone uses it.
  private readonly injector = inject(Injector);
  private readonly toast = inject(ToastService);

  protected readonly busy = signal(false);
  protected readonly isDisabled = computed(() => this.disabled() || this.busy());

  protected run(): void {
    if (this.busy() || this.disabled()) return;
    this.busy.set(true);
    const source = this.params();
    const query = typeof source === 'function' ? source() : source;
    this.injector.get(CsvExportService).download(this.path(), query, this.fileBase()).subscribe({
      next: (name) => {
        this.busy.set(false);
        this.toast.success(`Saved ${name}.`);
      },
      error: (err: unknown) => {
        this.busy.set(false);
        this.toast.error(extractServerErrorMessage(err, "Couldn't export this table. Please try again."));
      },
    });
  }
}
