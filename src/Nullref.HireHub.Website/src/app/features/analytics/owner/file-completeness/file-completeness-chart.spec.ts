import { ComponentFixture, TestBed } from '@angular/core/testing';
import { fileCompletenessReport } from '../owner-fixtures';
import { FileCompletenessChartComponent } from './file-completeness-chart';
import { buildFileChart, describe as describeReport } from './file-completeness-model';

describe('FileCompletenessChartComponent (Chunk 70)', () => {
  let fixture: ComponentFixture<FileCompletenessChartComponent>;
  const el = () => fixture.nativeElement as HTMLElement;
  const q = (id: string) => el().querySelector(`[data-testid="${id}"]`) as HTMLElement | null;

  function create(report = fileCompletenessReport()) {
    TestBed.configureTestingModule({ imports: [FileCompletenessChartComponent] });
    fixture = TestBed.createComponent(FileCompletenessChartComponent);
    fixture.componentRef.setInput('chart', buildFileChart(report));
    fixture.componentRef.setInput('summary', describeReport(report));
    fixture.detectChanges();
    return fixture.componentInstance;
  }

  const key = (k: string) => {
    q('fcc-hit')!.dispatchEvent(new KeyboardEvent('keydown', { key: k, bubbles: true, cancelable: true }));
    fixture.detectChanges();
  };

  it('names both patterns in a key, in words', () => {
    create();
    const legend = q('fcc-legend')!.textContent!;
    expect(legend).toContain('Travel: solid line, round markers');
    expect(legend).toContain('Per diem: dashed line, square markers');
    expect(q('fcc-line-PerDiem')!.getAttribute('class')).toContain('fcc__line--dashed');
    expect(q('fcc-line-Travel')!.getAttribute('class')).not.toContain('fcc__line--dashed');
  });

  it('has the plot as one tab stop with a polite live readout', () => {
    create();
    expect(q('fcc-hit')!.getAttribute('tabindex')).toBe('0');
    expect(q('fcc-readout')!.getAttribute('aria-live')).toBe('polite');
    expect(q('fcc-readout')!.textContent).toContain('arrow keys');
  });

  it('moves a month cursor with the arrow keys, Home, End and Escape', () => {
    create();
    key('End');
    expect(q('fcc-readout')!.textContent).toBe('Sep 2026: Travel 87% (41 of 47); Per diem 86% (18 of 21).');
    key('ArrowLeft');
    expect(q('fcc-readout')!.textContent).toContain('Aug 2026');
    key('Home');
    expect(q('fcc-readout')!.textContent).toContain('Oct 2025');
    key('ArrowLeft');
    expect(q('fcc-readout')!.textContent).toContain('Oct 2025');
    key('ArrowRight');
    expect(q('fcc-readout')!.textContent).toContain('Nov 2025');
    expect(q('fcc-hit')!.getAttribute('aria-label')).toContain('Nov 2025');
    key('Escape');
    expect(q('fcc-readout')!.textContent).toContain('arrow keys');
  });

  it('starts the cursor at the last month on ArrowLeft and ignores other keys', () => {
    create();
    key('x');
    expect(q('fcc-readout')!.textContent).toContain('arrow keys');
    key('ArrowLeft');
    expect(q('fcc-readout')!.textContent).toContain('Sep 2026');
  });

  it('shows words instead of a chart when no month has a figure', () => {
    const report = fileCompletenessReport();
    report.trend = [];
    create(report);
    expect(q('fcc-empty')!.textContent).toContain('no placements to chart');
    expect(q('fcc-svg')).toBeNull();
  });
});
