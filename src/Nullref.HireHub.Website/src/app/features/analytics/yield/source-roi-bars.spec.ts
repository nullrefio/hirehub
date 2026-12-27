import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { RoiRow, buildRoiRows, chartedRows } from './source-roi-model';
import { roiReport, roiRow } from './source-roi-fixtures';
import { SourceRoiBarsComponent } from './source-roi-bars';

@Component({
  standalone: true,
  imports: [SourceRoiBarsComponent],
  template: `<app-source-roi-bars [rows]="rows()" currency="USD" summary="Therapy is cheapest." />`,
})
class HostComponent {
  rows = signal<RoiRow[]>(chartedRows(buildRoiRows(roiReport([
    roiRow('Harborside Nursing'),
    roiRow('Northwind Therapy', { spend: 1640, startCount: 4, costPerStart: 410 }),
    roiRow('Mid', { spend: 3000, startCount: 3, costPerStart: 1000 }),
  ]))));
}

describe('SourceRoiBarsComponent', () => {
  let fixture: ReturnType<typeof TestBed.createComponent<HostComponent>>;
  const el = () => fixture.nativeElement as HTMLElement;
  const bar = (i: number) => el().querySelector<SVGElement>(`[data-bar-index="${i}"]`) as SVGElement;
  const press = (i: number, key: string) => {
    bar(i).dispatchEvent(new KeyboardEvent('keydown', { key, bubbles: true, cancelable: true }));
    fixture.detectChanges();
  };

  beforeEach(() => {
    TestBed.configureTestingModule({ imports: [HostComponent] });
    fixture = TestBed.createComponent(HostComponent);
    fixture.detectChanges();
  });

  it('draws one labelled image per source with the cost in words beside it', () => {
    expect(el().querySelectorAll('[role="img"]').length).toBe(3);
    expect(bar(0).getAttribute('aria-label')).toBe('Northwind Therapy: $410 per start, $1,640 spent for 4 starts, the lowest cost per start.');
    expect(bar(2).getAttribute('aria-label')).toContain('the highest cost per start');
    const words = Array.from(el().querySelectorAll('.roi-bars__value')).map((t) => t.textContent?.trim());
    expect(words).toEqual(['$410 per start (lowest)', '$1,000 per start', '$4,800 per start (highest)']);
  });

  it('is one tab stop and tells patterns apart as well as colours', () => {
    expect(el().querySelectorAll('[role="img"][tabindex="0"]').length).toBe(1);
    expect(bar(0).getAttribute('tabindex')).toBe('0');
    expect(bar(0).querySelector('.roi-bars__bar-pattern')).toBeNull();
    expect(bar(1).querySelector('.roi-bars__bar-pattern')).not.toBeNull();
    expect(bar(2).querySelector('.roi-bars__bar-pattern')).not.toBeNull();
    expect(el().querySelector('[data-testid="roi-bars-legend"]')?.textContent).toContain('Striped: highest cost per start');
  });

  it('moves with Up, Down, Home and End, never past the ends, and says where it is in a live region', () => {
    bar(0).focus();
    press(0, 'ArrowDown');
    expect(document.activeElement).toBe(bar(1));
    expect(bar(1).getAttribute('tabindex')).toBe('0');
    expect(bar(0).getAttribute('tabindex')).toBe('-1');
    press(1, 'End');
    expect(document.activeElement).toBe(bar(2));
    press(2, 'ArrowDown');
    expect(document.activeElement).toBe(bar(2));
    press(2, 'ArrowUp');
    expect(document.activeElement).toBe(bar(1));
    press(1, 'Home');
    expect(document.activeElement).toBe(bar(0));
    const live = el().querySelector('[data-testid="roi-bars-live"]') as HTMLElement;
    expect(live.getAttribute('aria-live')).toBe('polite');
    expect(live.textContent).toBe(bar(0).getAttribute('aria-label'));
  });

  it('ignores other keys', () => {
    bar(0).focus();
    press(0, 'a');
    expect(document.activeElement).toBe(bar(0));
  });

  it('says there is nothing to chart when no source qualifies', () => {
    fixture.componentInstance.rows.set([]);
    fixture.detectChanges();
    expect(el().querySelector('[data-testid="roi-bars-empty"]')?.textContent).toContain('nothing to chart');
    expect(el().querySelector('svg')).toBeNull();
  });
});
