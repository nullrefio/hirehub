import { ComponentFixture, TestBed } from '@angular/core/testing';
import { QuadrantNames, QuadrantPointInput, buildQuadrantLayout } from '../quadrant-model';
import { QuadrantChartComponent } from './quadrant-chart';

const names: QuadrantNames = { topLeft: 'Grow', topRight: 'Fix the process', bottomLeft: 'Fix the rates', bottomRight: 'Rethink' };
const points: QuadrantPointInput[] = [
  { id: 'a', label: 'Aspen', x: 1, y: 3000, size: 2, href: '/clients/a' },
  { id: 'b', label: 'Birch', x: 3, y: 2000, size: 6, href: '/clients/b' },
  { id: 'c', label: 'Cedar', x: 5, y: 1000, size: 4, href: '/clients/c' },
];
const layoutOf = (p = points) =>
  buildQuadrantLayout({ points: p, xDivider: 3, yDivider: 2000, names, xTitle: 'Effort', yTitle: 'GP', formatX: String, formatY: (v) => `$${v}`, xDividerLabel: 'Median 3 submittals per start', yDividerLabel: 'Median $2,000 GP per start' });

describe('QuadrantChartComponent (Chunk 65b)', () => {
  let fixture: ComponentFixture<QuadrantChartComponent>;
  const el = () => fixture.nativeElement as HTMLElement;
  const q = (id: string) => el().querySelector(`[data-testid="${id}"]`) as HTMLElement | null;
  const bubbles = () => Array.from(el().querySelectorAll('g.qc__bubble')) as SVGElement[];

  async function create(layout = layoutOf()) {
    TestBed.configureTestingModule({ imports: [QuadrantChartComponent] });
    fixture = TestBed.createComponent(QuadrantChartComponent);
    fixture.componentRef.setInput('layout', layout);
    fixture.componentRef.setInput('summary', 'Quadrant summary.');
    fixture.detectChanges();
    await fixture.whenStable();
  }
  const key = async (target: Element, name: string) => {
    target.dispatchEvent(new KeyboardEvent('keydown', { key: name, bubbles: true, cancelable: true }));
    fixture.detectChanges();
    await fixture.whenStable();
  };

  it('draws the four named corners, both dashed dividers with their captions, and a legend naming each quadrant and its count', async () => {
    await create();
    expect(q('qc-corner-topLeft')?.textContent).toBe('Grow');
    expect(q('qc-corner-bottomRight')?.textContent).toBe('Rethink');
    expect(q('qc-divider-x-label')?.textContent).toBe('Median 3 submittals per start');
    expect(q('qc-divider-y-label')?.textContent).toBe('Median $2,000 GP per start');
    expect(q('qc-legend')?.textContent).toContain('Grow: 1');
    expect(bubbles()).toHaveLength(3);
  });

  it('describes the chart for assistive technology, including the tie rule and size meaning', async () => {
    await create();
    const desc = el().querySelector('desc')!.textContent!;
    expect(desc).toContain('Quadrant summary.');
    expect(desc).toContain('at or above the divider');
    expect(desc).toContain('Bubble area');
  });

  it('is one roving tab stop: arrow keys move focus in x order, Home and End jump, and the readout follows', async () => {
    await create();
    expect(bubbles().map((b) => b.getAttribute('tabindex'))).toEqual(['0', '-1', '-1']);
    await key(bubbles()[0], 'ArrowRight');
    expect(bubbles().map((b) => b.getAttribute('tabindex'))).toEqual(['-1', '0', '-1']);
    expect(q('qc-readout')?.textContent).toContain('Birch: Fix the process');
    await key(bubbles()[1], 'End');
    expect(q('qc-readout')?.textContent).toContain('Cedar: Rethink');
    await key(bubbles()[2], 'Home');
    expect(q('qc-readout')?.textContent).toContain('Aspen: Grow');
    await key(bubbles()[0], 'Escape');
    expect(q('qc-readout')?.textContent).toContain('arrow keys');
    expect(q('qc-readout')?.getAttribute('aria-live')).toBe('polite');
  });

  it('opens the focused client on Enter and on click', async () => {
    await create();
    const opened: string[] = [];
    fixture.componentInstance.opened.subscribe((h) => opened.push(h));
    await key(bubbles()[1], 'Enter');
    bubbles()[2].dispatchEvent(new MouseEvent('click', { bubbles: true }));
    expect(opened).toEqual(['/clients/b', '/clients/c']);
  });

  it('shows the empty text instead of a plot when there is nothing to plot', async () => {
    await create(layoutOf([]));
    expect(q('qc-empty')).not.toBeNull();
    expect(el().querySelector('svg.qc__svg')).toBeNull();
  });
});
