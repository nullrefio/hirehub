import { ComponentFixture, TestBed } from '@angular/core/testing';
import { SparklineComponent } from './sparkline';

describe('SparklineComponent', () => {
  let fixture: ComponentFixture<SparklineComponent>;
  const el = () => fixture.nativeElement as HTMLElement;
  const q = (id: string) => el().querySelector(`[data-testid="${id}"]`);

  function create(values: number[], labels: string[] = []) {
    TestBed.configureTestingModule({ imports: [SparklineComponent] });
    fixture = TestBed.createComponent(SparklineComponent);
    fixture.componentRef.setInput('values', values);
    fixture.componentRef.setInput('labels', labels);
    fixture.componentRef.setInput('noun', 'interviews');
    fixture.componentRef.setInput('chartTitle', 'Interviews: last 12 weeks');
    fixture.detectChanges();
    return fixture.componentInstance;
  }

  it('names the chart and describes it in words, so the line is never the only signal', () => {
    create([0, 3, 1], ['a', 'b', 'c']);
    const svg = q('sparkline')!;
    expect(svg.getAttribute('role')).toBe('img');
    expect(el().querySelector('title')?.textContent).toBe('Interviews: last 12 weeks');
    expect(el().querySelector('desc')?.textContent).toContain('number of interviews: 0, 3, 1');
    const ids = svg.getAttribute('aria-labelledby')!.split(' ');
    expect(ids).toHaveLength(2);
    ids.forEach((id) => expect(el().querySelector('#' + id)).not.toBeNull());
  });

  it('draws a ring on the current week and a square on an earlier busiest week', () => {
    create([0, 5, 1]);
    expect(q('sparkline-now')).not.toBeNull();
    expect(q('sparkline-peak')).not.toBeNull();
  });

  it('draws no square when the busiest week is the current one', () => {
    create([0, 1, 5]);
    expect(q('sparkline-now')).not.toBeNull();
    expect(q('sparkline-peak')).toBeNull();
  });

  it('shows only the baseline and a plain sentence when every week is zero', () => {
    create([0, 0, 0]);
    expect(el().querySelector('.spark__area')).toBeNull();
    expect(el().querySelector('desc')?.textContent).toBe('No interviews in the last 3 weeks.');
  });

  it('gives each sparkline its own ids', () => {
    create([1]);
    const first = q('sparkline')!.getAttribute('aria-labelledby');
    TestBed.resetTestingModule();
    create([1]);
    expect(q('sparkline')!.getAttribute('aria-labelledby')).not.toBe(first);
  });

  it('draws a dashed goal line and names it in words under the chart (Chunk 62c)', () => {
    create([0, 3, 1]);
    fixture.componentRef.setInput('goal', { value: 5, label: 'team target 5 a week' });
    fixture.detectChanges();
    const line = q('sparkline-goal')!;
    expect(line.classList.contains('goal-line')).toBe(true);
    expect(Number(line.getAttribute('y1'))).toBeLessThan(Number(q('sparkline-now')!.getAttribute('cy')));
    expect(q('sparkline-goal-text')?.textContent?.trim()).toBe('Dashed line: team target 5 a week');
    expect(el().querySelector('desc')?.textContent).toContain('The dashed line marks team target 5 a week');
  });

  it('draws no goal line and no caption without a target (Chunk 62c)', () => {
    create([0, 3, 1]);
    expect(q('sparkline-goal')).toBeNull();
    expect(q('sparkline-goal-text')).toBeNull();
  });
});
