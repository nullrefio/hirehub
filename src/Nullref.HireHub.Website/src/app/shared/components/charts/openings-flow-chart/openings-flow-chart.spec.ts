import { ComponentFixture, TestBed } from '@angular/core/testing';
import { FlowPointInput } from '../openings-flow-chart-model';
import { OpeningsFlowChartComponent } from './openings-flow-chart';

const points = (): FlowPointInput[] => [
  { label: '2026-03-02', opened: 3, filled: 1, backlog: 10, partial: false, meanAge: 6 },
  { label: '2026-03-09', opened: 4, filled: 2, backlog: 12, partial: false, meanAge: 8.5 },
  { label: '2026-03-16', opened: 1, filled: 3, backlog: 10, partial: false },
  { label: '2026-03-23', opened: 2, filled: 1, backlog: 11, partial: true },
];

describe('OpeningsFlowChartComponent', () => {
  let fixture: ComponentFixture<OpeningsFlowChartComponent>;
  const el = () => fixture.nativeElement as HTMLElement;
  const hit = () => el().querySelector('[data-testid="ofc-hit"]') as SVGRectElement;
  const key = (name: string) => {
    hit().dispatchEvent(new KeyboardEvent('keydown', { key: name, cancelable: true, bubbles: true }));
    fixture.detectChanges();
  };

  function create(input: FlowPointInput[] = points()) {
    TestBed.configureTestingModule({ imports: [OpeningsFlowChartComponent] });
    fixture = TestBed.createComponent(OpeningsFlowChartComponent);
    fixture.componentRef.setInput('points', input);
    fixture.componentRef.setInput('chartTitle', 'Openings per week');
    fixture.componentRef.setInput('summary', 'Backlog grew from 8 to 11.');
    fixture.detectChanges();
    return fixture.componentInstance;
  }

  it('shows the one-sentence summary as text and as the SVG description, and titles the chart', () => {
    create();

    expect(el().querySelector('[data-testid="ofc-summary"]')?.textContent).toContain('Backlog grew from 8 to 11.');
    expect(el().querySelector('desc')?.textContent).toContain('Backlog grew from 8 to 11.');
    expect(el().querySelector('title')?.textContent).toContain('Openings per week');
  });

  it('draws three lines that differ by style and three marker shapes, one per week each', () => {
    create();

    expect(el().querySelector('path.ofc__line--opened')).not.toBeNull();
    expect(el().querySelector('path.ofc__line--filled')).not.toBeNull();
    expect(el().querySelector('path.ofc__line--backlog')).not.toBeNull();
    expect(el().querySelectorAll('[data-testid="ofc-svg"] circle.ofc__mark--opened').length).toBe(4);
    expect(el().querySelectorAll('[data-testid="ofc-svg"] rect.ofc__mark--filled').length).toBe(4);
    expect(el().querySelectorAll('[data-testid="ofc-svg"] polygon.ofc__mark--backlog').length).toBe(4);
  });

  it('draws the mean age of open openings as its own panel with a different line style, triangle markers and a word label', () => {
    create();

    expect(el().querySelector('[data-testid="ofc-age-svg"]')).not.toBeNull();
    expect(el().querySelector('[data-testid="ofc-age-path"]')?.getAttribute('d')).toContain('M');
    expect(el().querySelectorAll('.ofc__mark--age').length).toBeGreaterThanOrEqual(2);
    expect(el().querySelector('[data-testid="ofc-label-age"]')?.textContent).toContain('Mean age');
    expect(el().querySelector('[data-testid="ofc-legend"]')?.textContent).toContain('Mean age of open openings');
  });

  it('leaves the age panel out when no week has a mean age', () => {
    create(points().map((p) => ({ ...p, meanAge: null })));

    expect(el().querySelector('[data-testid="ofc-age-svg"]')).toBeNull();
    expect(el().querySelector('[data-testid="ofc-legend"]')?.textContent).not.toContain('Mean age');
  });

  it('draws the week still running with hollow markers', () => {
    create();

    expect(el().querySelectorAll('[data-testid="ofc-svg"] circle.ofc__mark--partial').length).toBe(1);
    expect(el().querySelectorAll('[data-testid="ofc-svg"] rect.ofc__mark--partial').length).toBe(1);
  });

  it('shades both kinds of gap between the opened and filled lines, with a key that names them', () => {
    create();

    expect(el().querySelector('[data-gap="growing"]')).not.toBeNull();
    expect(el().querySelector('[data-gap="shrinking"]')).not.toBeNull();
    const legend = el().querySelector('[data-testid="ofc-legend"]')?.textContent?.replace(/\s+/g, ' ');
    expect(legend).toContain('Opened (left axis)');
    expect(legend).toContain('Filled (left axis)');
    expect(legend).toContain('Open backlog (right axis)');
    expect(legend).toContain('More opened than filled');
    expect(legend).toContain('More filled than opened');
  });

  it('labels each line at its end in words, so colour is not the only way to tell them apart', () => {
    create();

    expect(el().querySelector('[data-testid="ofc-label-opened"]')?.textContent?.trim()).toBe('Opened 2');
    expect(el().querySelector('[data-testid="ofc-label-filled"]')?.textContent?.trim()).toBe('Filled 1');
    expect(el().querySelector('[data-testid="ofc-label-backlog"]')?.textContent?.trim()).toBe('Open backlog 11');
  });

  it('is one tab stop with a full aria-label that starts with instructions', () => {
    create();

    expect(hit().getAttribute('tabindex')).toBe('0');
    expect(hit().getAttribute('role')).toBe('img');
    expect(hit().getAttribute('aria-label')).toContain('Openings per week');
    expect(el().querySelector('[data-testid="ofc-readout"]')?.getAttribute('aria-live')).toBe('polite');
    expect(el().querySelector('[data-testid="ofc-readout"]')?.textContent).toContain('arrow keys');
  });

  it('reads a week out in words as the arrow keys move through the weeks, and clears with Escape', () => {
    create();

    key('ArrowRight');
    expect(el().querySelector('[data-testid="ofc-readout"]')?.textContent).toContain('3 opened, 1 filled (2 more opened than filled), 10 open at the end of the week');
    key('ArrowRight');
    expect(el().querySelector('[data-testid="ofc-readout"]')?.textContent).toContain('4 opened, 2 filled (2 more opened than filled), 12 open');
    key('End');
    expect(el().querySelector('[data-testid="ofc-readout"]')?.textContent).toContain('not over yet');
    key('ArrowRight'); // stays on the last week
    expect(el().querySelector('[data-testid="ofc-readout"]')?.textContent).toContain('2 opened, 1 filled (1 more opened than filled), 11 open');
    key('Home');
    expect(el().querySelector('[data-testid="ofc-readout"]')?.textContent).toContain('3 opened');
    key('Escape');
    expect(el().querySelector('[data-testid="ofc-readout"]')?.textContent).toContain('arrow keys');
    expect(el().querySelector('.ofc__cursor')).toBeNull();
  });

  it('starts from the last week when the left arrow is the first key pressed', () => {
    create();

    key('ArrowLeft');

    expect(el().querySelector('[data-testid="ofc-readout"]')?.textContent).toContain('2 opened, 1 filled (1 more opened than filled), 11 open');
    expect(el().querySelector('.ofc__cursor')).not.toBeNull();
  });

  it('shows the empty text and no chart when there are no weeks', () => {
    create([]);

    expect(el().querySelector('[data-testid="ofc-empty"]')).not.toBeNull();
    expect(el().querySelector('svg[data-testid="ofc-svg"]')).toBeNull();
  });
});
