import { ComponentFixture, TestBed } from '@angular/core/testing';
import { bookedGpReport, bgpWeek } from '../owner-fixtures';
import { buildBookedGpChart } from '../owner-model';
import { BookedGpChartComponent } from './booked-gp-chart';

describe('BookedGpChartComponent (Chunk 64a)', () => {
  let fixture: ComponentFixture<BookedGpChartComponent>;
  const el = () => fixture.nativeElement as HTMLElement;
  const q = (id: string) => el().querySelector(`[data-testid="${id}"]`) as HTMLElement | null;

  async function create(report = bookedGpReport()) {
    TestBed.configureTestingModule({ imports: [BookedGpChartComponent] });
    fixture = TestBed.createComponent(BookedGpChartComponent);
    fixture.componentRef.setInput('chart', buildBookedGpChart(report));
    fixture.componentRef.setInput('summary', 'A one-sentence summary.');
    fixture.detectChanges();
    await fixture.whenStable();
  }
  const key = async (name: string) => {
    q('bgc-hit')!.dispatchEvent(new KeyboardEvent('keydown', { key: name, bubbles: true, cancelable: true }));
    fixture.detectChanges();
    await fixture.whenStable();
  };

  it('draws a solid contracted area, a hatched upside area and a dashed expected line, and names all three in the legend', async () => {
    await create();
    const svg = el().querySelector('.bgc__svg') as SVGElement;
    expect(svg).not.toBeNull();
    expect(svg.querySelector('[data-testid="bgc-contracted"]')?.getAttribute('d')).toContain('Z');
    expect(svg.querySelector('[data-testid="bgc-upside"]')?.getAttribute('fill')).toMatch(/^url\(#bgc-\d+-hatch\)$/);
    expect(svg.querySelector('pattern')).not.toBeNull();
    expect(svg.querySelector('[data-testid="bgc-expected"]')).not.toBeNull();
    const legend = q('bgc-legend')!.textContent!;
    expect(legend).toContain('Solid fill: contracted');
    expect(legend).toContain('Hatched fill: upside');
    expect(legend).toContain('Dashed line: expected');
  });

  it('omits the hatched area and the expected line, and their legend entries, when the report has neither', async () => {
    await create(bookedGpReport({ weeks: [bgpWeek(0, { upside: 0, expected: null, endingCount: 0 }), bgpWeek(1, { upside: 0, expected: null, endingCount: 0 })] }));
    expect(q('bgc-upside')).toBeNull();
    expect(q('bgc-expected')).toBeNull();
    expect(q('bgc-legend')!.textContent).not.toContain('Hatched');
    expect(q('bgc-legend')!.textContent).not.toContain('Dashed');
  });

  it('makes the plot one tab stop with a description and an aria-live readout', async () => {
    await create();
    const hit = q('bgc-hit')!;
    expect(hit.getAttribute('tabindex')).toBe('0');
    expect(el().querySelectorAll('[tabindex]')).toHaveLength(1);
    expect(q('bgc-readout')?.getAttribute('aria-live')).toBe('polite');
    expect(el().querySelector('desc')?.textContent).toContain('A one-sentence summary.');
    expect(q('bgc-readout')?.textContent).toContain('arrow keys');
  });

  it('moves a week cursor with the arrow keys, Home, End and Escape, and says what the week holds', async () => {
    await create();
    await key('ArrowRight');
    expect(q('bgc-readout')?.textContent).toContain('Week of 26 Oct (this week): $10,000 contracted from 8 assignments');
    await key('ArrowRight');
    expect(q('bgc-readout')?.textContent).toContain('Week of 2 Nov: $9,000 contracted');
    expect(q('bgc-readout')?.textContent).toContain('$2,000 more if the 2 assignments ending are extended');
    expect(el().querySelector('.bgc__cursor')).not.toBeNull();
    await key('End');
    expect(q('bgc-readout')?.textContent).toContain('Week of 9 Nov');
    await key('ArrowRight');
    expect(q('bgc-readout')?.textContent).toContain('Week of 9 Nov');
    await key('Home');
    expect(q('bgc-readout')?.textContent).toContain('this week');
    await key('ArrowLeft');
    expect(q('bgc-readout')?.textContent).toContain('this week');
    await key('Escape');
    expect(q('bgc-readout')?.textContent).toContain('arrow keys');
    expect(el().querySelector('.bgc__cursor')).toBeNull();
    expect(q('bgc-hit')?.getAttribute('aria-label')).toContain('Gross profit on the books');
  });

  it('starts from the last week on ArrowLeft and ignores other keys', async () => {
    await create();
    await key('ArrowLeft');
    expect(q('bgc-readout')?.textContent).toContain('Week of 9 Nov');
    await key('a');
    expect(q('bgc-readout')?.textContent).toContain('Week of 9 Nov');
  });

  it('shows the reason instead of a chart when there is nothing to draw', async () => {
    await create(bookedGpReport({ ratesHidden: true }));
    expect(q('bgc-empty')?.textContent).toContain('Rates are hidden');
    expect(el().querySelector('.bgc__svg')).toBeNull();
  });
});
