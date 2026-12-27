import { ComponentFixture, TestBed } from '@angular/core/testing';
import { headsReport, headsWeek } from '../owner-fixtures';
import { buildHeadsChart } from '../owner-model';
import { HeadsChartComponent } from './heads-chart';

describe('HeadsChartComponent (Chunk 64a)', () => {
  let fixture: ComponentFixture<HeadsChartComponent>;
  const el = () => fixture.nativeElement as HTMLElement;
  const q = (id: string) => el().querySelector(`[data-testid="${id}"]`) as HTMLElement | null;

  async function create(report = headsReport()) {
    TestBed.configureTestingModule({ imports: [HeadsChartComponent] });
    fixture = TestBed.createComponent(HeadsChartComponent);
    fixture.componentRef.setInput('chart', buildHeadsChart(report));
    fixture.componentRef.setInput('summary', 'Heads summary.');
    fixture.detectChanges();
    await fixture.whenStable();
  }
  const key = async (name: string) => {
    q('hc-hit')!.dispatchEvent(new KeyboardEvent('keydown', { key: name, bubbles: true, cancelable: true }));
    fixture.detectChanges();
    await fixture.whenStable();
  };

  it('draws the past as a solid line and the weeks ahead as a dashed line with hollow markers, plus a Today line labelled in words', async () => {
    await create();
    const svg = el().querySelector('.hc__svg') as SVGElement;
    expect(svg.querySelector('[data-testid="hc-solid"]')).not.toBeNull();
    const dashed = svg.querySelector('[data-testid="hc-dashed"]');
    expect(dashed?.classList.contains('hc__line--ahead')).toBe(true);
    expect(svg.querySelectorAll('circle.hc__mark')).toHaveLength(6);
    expect(svg.querySelectorAll('circle.hc__mark--ahead')).toHaveLength(3);
    expect(svg.querySelector('[data-testid="hc-today"]')).not.toBeNull();
    expect(svg.querySelector('[data-testid="hc-today-label"]')?.textContent).toBe('Today');
    const legend = q('hc-legend')!.textContent!;
    expect(legend).toContain('Solid line');
    expect(legend).toContain('Dashed line, hollow markers');
    expect(legend).toContain('Dashed vertical line: today');
  });

  it('leaves out the Today line and the dashed legend entry when the range has no future weeks and misses this week', async () => {
    await create(headsReport({ weeks: [0, 1].map((i) => headsWeek(i, { isCurrent: false, isFuture: false })) }));
    expect(q('hc-today')).toBeNull();
    expect(q('hc-dashed')).toBeNull();
    expect(q('hc-legend')!.textContent).not.toContain('Dashed');
  });

  it('is one tab stop whose arrow keys read each week through an aria-live readout', async () => {
    await create();
    expect(el().querySelectorAll('[tabindex]')).toHaveLength(1);
    expect(q('hc-readout')?.getAttribute('aria-live')).toBe('polite');
    await key('Home');
    expect(q('hc-readout')?.textContent).toBe('Week of 12 Oct: 10 people on billing.');
    await key('ArrowRight');
    await key('ArrowRight');
    expect(q('hc-readout')?.textContent).toContain('(this week): 12 people on billing');
    await key('End');
    expect(q('hc-readout')?.textContent).toBe('Week of 16 Nov: 15 people on billing, from assignments already booked.');
    await key('ArrowRight');
    expect(q('hc-readout')?.textContent).toContain('Week of 16 Nov');
    await key('Escape');
    expect(q('hc-readout')?.textContent).toContain('arrow keys');
    expect(el().querySelector('desc')?.textContent).toContain('Heads summary.');
  });

  it('shows the count and the reason when the weekly figures are withheld', async () => {
    await create(headsReport({ isSuppressed: true, candidateCount: 3, weeks: [headsWeek(0, { heads: null })] }));
    expect(q('hc-empty')?.textContent).toContain('Only 3 people');
    expect(el().querySelector('.hc__svg')).toBeNull();
  });
});
