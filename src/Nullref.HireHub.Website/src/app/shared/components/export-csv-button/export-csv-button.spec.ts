import { Component, signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Subject, of, throwError } from 'rxjs';
import { ToastService } from '../../notifications/toast.service';
import { CsvExportService } from '../../services/csv-export.service';
import { ExportParams } from '../../utils/csv-export';
import { ExportCsvButtonComponent } from './export-csv-button';

@Component({
  imports: [ExportCsvButtonComponent],
  template: `<app-export-csv-button path="/analytics/export" fileBase="funnel" subject="the funnel table" [params]="params()" [disabled]="off()" />`,
})
class HostComponent {
  readonly params = signal<ExportParams | (() => ExportParams)>({ Report: 'funnel' });
  readonly off = signal(false);
}

describe('ExportCsvButtonComponent', () => {
  let fixture: ComponentFixture<HostComponent>;
  let download: ReturnType<typeof vi.fn>;
  let toast: { success: ReturnType<typeof vi.fn>; error: ReturnType<typeof vi.fn> };

  const button = () => fixture.nativeElement.querySelector('button') as HTMLButtonElement;

  beforeEach(() => {
    download = vi.fn().mockReturnValue(of('funnel-2026-10-09.csv'));
    toast = { success: vi.fn(), error: vi.fn() };
    TestBed.configureTestingModule({
      imports: [HostComponent],
      providers: [
        { provide: CsvExportService, useValue: { download } },
        { provide: ToastService, useValue: toast },
      ],
    });
    fixture = TestBed.createComponent(HostComponent);
    fixture.detectChanges();
  });

  it('names what is exported for screen readers', () => {
    expect(button().textContent).toMatch(/Export\s+CSV/);
    expect(button().textContent).toContain('CSV of the funnel table');
  });

  it('downloads with the path, params and file base, then confirms with the saved name', () => {
    button().click();
    expect(download).toHaveBeenCalledWith('/analytics/export', { Report: 'funnel' }, 'funnel');
    expect(toast.success).toHaveBeenCalledWith('Saved funnel-2026-10-09.csv.');
  });

  it('builds params from a function at the moment of the click', () => {
    let from = '2026-10-01';
    fixture.componentInstance.params.set(() => ({ Report: 'funnel', From: from }));
    fixture.detectChanges();
    from = '2026-10-05';
    button().click();
    expect(download).toHaveBeenCalledWith('/analytics/export', { Report: 'funnel', From: '2026-10-05' }, 'funnel');
  });

  it('says Exporting while it runs and ignores another click', () => {
    const pending = new Subject<string>();
    download.mockReturnValue(pending);
    button().click();
    fixture.detectChanges();
    expect(button().textContent).toContain('Exporting');
    expect(button().disabled).toBe(true);
    button().click();
    expect(download).toHaveBeenCalledTimes(1);
    pending.next('a.csv');
    pending.complete();
    fixture.detectChanges();
    expect(button().textContent).toMatch(/Export\s+CSV/);
    expect(button().disabled).toBe(false);
  });

  it('shows the server reason in a toast when it fails, and can be tried again', () => {
    download.mockReturnValue(throwError(() => ({ error: { message: 'Too many rows to export.' } })));
    button().click();
    fixture.detectChanges();
    expect(toast.error).toHaveBeenCalledWith('Too many rows to export.');
    expect(button().disabled).toBe(false);
  });

  it('does nothing while disabled', () => {
    fixture.componentInstance.off.set(true);
    fixture.detectChanges();
    expect(button().disabled).toBe(true);
    button().click();
    expect(download).not.toHaveBeenCalled();
  });
});
