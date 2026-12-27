import { TestBed } from '@angular/core/testing';
import { buildDonut } from '../donut-model';
import { DonutChartComponent } from './donut-chart';

describe('DonutChartComponent', () => {
  function create(values: number[]) {
    TestBed.configureTestingModule({});
    const fixture = TestBed.createComponent(DonutChartComponent);
    fixture.componentRef.setInput('model', buildDonut(values.map((v, i) => ({ key: `k${i}`, label: `Stage ${i}`, value: v }))));
    fixture.componentRef.setInput('chartTitle', 'Candidates by stage');
    fixture.componentRef.setInput('summary', 'A summary sentence.');
    fixture.componentRef.setInput('noun', 'candidates');
    fixture.componentRef.setInput('categoryHeading', 'Stage');
    fixture.detectChanges();
    return fixture;
  }
  const el = (f: { nativeElement: unknown }) => f.nativeElement as HTMLElement;

  it('draws a segment per group, the total in the middle, and a legend with every count', () => {
    const fixture = create([5, 3]);
    expect(el(fixture).querySelectorAll('[data-testid^="donut-segment-"]').length).toBe(2);
    expect(el(fixture).querySelector('[data-testid="donut-total"]')!.textContent).toBe('8');
    const legend = el(fixture).querySelector('[data-testid="donut-legend"]')!.textContent!;
    expect(legend).toContain('Stage 0');
    expect(legend).toContain('5 · 63%');
    expect(el(fixture).querySelector('[data-testid="donut-summary"]')!.textContent).toBe('A summary sentence.');
    expect(el(fixture).querySelector('[data-testid="donut-small-n"]')).toBeNull();
  });

  it('shows counts only, with a words note, for fewer than five', () => {
    const fixture = create([2, 1]);
    const legend = el(fixture).querySelector('[data-testid="donut-legend"]')!.textContent!;
    expect(legend).not.toContain('%');
    expect(el(fixture).querySelector('[data-testid="donut-small-n"]')!.textContent).toContain('counts only');
  });

  it('says there is nothing to chart when empty', () => {
    const fixture = create([]);
    expect(el(fixture).querySelector('[data-testid="donut-empty"]')).not.toBeNull();
    expect(el(fixture).querySelector('[data-testid="donut-svg"]')).toBeNull();
  });

  it('toggles a data table with the same numbers', () => {
    const fixture = create([5, 3]);
    expect(el(fixture).querySelector('[data-testid="donut-table"]')).toBeNull();
    (el(fixture).querySelector('[data-testid="donut-table-toggle"]') as HTMLButtonElement).click();
    fixture.detectChanges();
    const rows = el(fixture).querySelectorAll('[data-testid="donut-table"] tbody tr');
    expect(rows.length).toBe(2);
    expect(rows[0].textContent).toContain('Stage 0');
    expect(rows[0].textContent).toContain('5');
    expect(rows[0].textContent).toContain('63%');
  });

  it('puts the pattern on segments beyond the first, not only a colour', () => {
    const fixture = create([5, 3, 2]);
    expect(el(fixture).querySelectorAll('.donut__segment-pattern').length).toBe(2);
    expect(el(fixture).querySelectorAll('.donut__swatch rect').length).toBeGreaterThan(3);
  });
});
