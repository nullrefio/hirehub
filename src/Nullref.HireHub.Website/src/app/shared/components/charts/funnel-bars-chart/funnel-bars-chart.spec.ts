import { ComponentFixture, TestBed } from '@angular/core/testing';
import { FunnelRowInput, FunnelStep } from '../funnel-bars-model';
import { FunnelBarsChartComponent } from './funnel-bars-chart';

const steps: FunnelStep[] = [
  { key: 'a', label: 'Submittals', slot: 1, pattern: 'solid' },
  { key: 'b', label: 'Interviews', slot: 2, pattern: 'stripes' },
  { key: 'c', label: 'Offers', slot: 4, pattern: 'dots' },
  { key: 'd', label: 'Starts', slot: 3, pattern: 'cross' },
];
const row = (key: string, counts: number[] | null, over: Partial<FunnelRowInput> = {}): FunnelRowInput => ({
  key,
  label: `Recruiter ${key}`,
  counts,
  endText: '40% to interview',
  ariaLabel: `Recruiter ${key}: label`,
  ...over,
});

describe('FunnelBarsChartComponent', () => {
  let fixture: ComponentFixture<FunnelBarsChartComponent>;
  const el = () => fixture.nativeElement as HTMLElement;

  function create(rows: FunnelRowInput[]) {
    TestBed.configureTestingModule({ imports: [FunnelBarsChartComponent] });
    fixture = TestBed.createComponent(FunnelBarsChartComponent);
    fixture.componentRef.setInput('steps', steps);
    fixture.componentRef.setInput('rows', rows);
    fixture.componentRef.setInput('chartTitle', 'Conversion per recruiter');
    fixture.componentRef.setInput('summary', 'Ann converts best.');
    fixture.detectChanges();
    return fixture.componentInstance;
  }

  const rowEl = (key: string) => el().querySelector(`[data-testid="fbc-row-${key}"]`) as SVGGElement;

  it('shows the one-sentence summary as text and as the SVG description', () => {
    create([row('a', [10, 4, 2, 1])]);

    expect(el().querySelector('[data-testid="fbc-summary"]')?.textContent).toContain('Ann converts best.');
    expect(el().querySelector('desc')?.textContent).toContain('Ann converts best.');
    expect(el().querySelector('title')?.textContent).toContain('Conversion per recruiter');
  });

  it('draws one bar per step with a count printed after it, and the end-of-row text', () => {
    create([row('a', [10, 4, 2, 1])]);

    const r = rowEl('a');
    expect(r.querySelectorAll('.fbc__bar').length).toBe(4);
    expect(Array.from(r.querySelectorAll('.fbc__count')).map((t) => t.textContent?.trim())).toEqual(['10', '4', '2', '1']);
    expect(r.querySelector('.fbc__end')?.textContent?.trim()).toBe('40% to interview');
    expect(r.querySelector('.fbc__name')?.textContent?.trim()).toBe('Recruiter a');
  });

  it('gives every row a role, a full aria-label and a native tooltip, never colour alone', () => {
    create([row('a', [10, 4, 2, 1])]);

    const r = rowEl('a');
    expect(r.getAttribute('role')).toBe('img');
    expect(r.getAttribute('aria-label')).toBe('Recruiter a: label');
    expect(r.querySelector('title')?.textContent).toBe('Recruiter a: label');
  });

  it('textures every step but the first, and the legend names each step', () => {
    create([row('a', [10, 4, 2, 1])]);

    // Interviews (stripes), offers (dots), starts (cross) are textured over their colour; submittals is solid.
    expect(el().querySelectorAll('.fbc__bar-pattern').length).toBe(3);
    expect(Array.from(el().querySelectorAll('[data-testid="fbc-legend"] li')).map((li) => li.textContent?.trim())).toEqual(['Submittals', 'Interviews', 'Offers', 'Starts']);
  });

  it('draws a withheld row as its note with no bars', () => {
    create([row('a', [10, 4, 2, 1]), row('b', null, { note: '3 submittals: too few to compare', endText: 'withheld' })]);

    const b = rowEl('b');
    expect(b.querySelectorAll('.fbc__bar').length).toBe(0);
    expect(b.querySelector('.fbc__note')?.textContent?.trim()).toBe('3 submittals: too few to compare');
    expect(b.querySelector('.fbc__end')?.textContent?.trim()).toBe('withheld');
  });

  it('does not draw a bar for a zero count but still prints the 0', () => {
    create([row('a', [10, 0, 0, 0])]);

    const r = rowEl('a');
    expect(r.querySelectorAll('.fbc__bar').length).toBe(1);
    expect(Array.from(r.querySelectorAll('.fbc__count')).map((t) => t.textContent?.trim())).toEqual(['10', '0', '0', '0']);
  });

  it('has one tab stop for the whole chart, and the arrow keys, Home and End move between rows', () => {
    create([row('a', [3, 2, 1, 0]), row('b', [3, 2, 1, 0]), row('c', [3, 2, 1, 0])]);

    expect(Array.from(el().querySelectorAll('.fbc__row')).map((g) => g.getAttribute('tabindex'))).toEqual(['0', '-1', '-1']);

    const focusSpy = vi.spyOn(rowEl('b'), 'focus');
    rowEl('a').dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowDown', bubbles: true, cancelable: true }));
    expect(focusSpy).toHaveBeenCalled();

    const lastSpy = vi.spyOn(rowEl('c'), 'focus');
    rowEl('a').dispatchEvent(new KeyboardEvent('keydown', { key: 'End', bubbles: true, cancelable: true }));
    expect(lastSpy).toHaveBeenCalled();

    // Focus moving to the second row moves the tab stop with it.
    rowEl('b').dispatchEvent(new FocusEvent('focus'));
    fixture.detectChanges();
    expect(Array.from(el().querySelectorAll('.fbc__row')).map((g) => g.getAttribute('tabindex'))).toEqual(['-1', '0', '-1']);
  });

  it('shows the empty text instead of a chart when there are no rows', () => {
    create([]);

    expect(el().querySelector('[data-testid="fbc-empty"]')?.textContent).toContain('Nothing to chart');
    expect(el().querySelector('svg.fbc__svg')).toBeNull();
  });

  it('draws a dashed tick on a step with a target, prints it in words and names it in the legend (Chunk 62c)', () => {
    create([row('a', [10, 4, 2, 1], { goals: [{ value: 8, label: 'target 8' }, null, null, null] }), row('b', [5, 5, 0, 0])]);

    expect(el().querySelectorAll('[data-testid="fbc-goal"]')).toHaveLength(1);
    const counts = Array.from(el().querySelectorAll('.fbc__count')).map((t) => t.textContent?.trim());
    expect(counts[0]).toBe('10, target 8');
    expect(counts[1]).toBe('4');
    expect(el().querySelector('[data-testid="fbc-goal-key"]')?.textContent).toContain('Dashed tick on a bar');
  });

  it('shows no tick and no goal key without targets (Chunk 62c)', () => {
    create([row('a', [10, 4, 2, 1])]);

    expect(el().querySelector('[data-testid="fbc-goal"]')).toBeNull();
    expect(el().querySelector('[data-testid="fbc-goal-key"]')).toBeNull();
  });
});
