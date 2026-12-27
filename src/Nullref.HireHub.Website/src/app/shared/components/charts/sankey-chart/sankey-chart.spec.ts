import { ComponentFixture, TestBed } from '@angular/core/testing';
import { SankeyInput } from '../sankey-model';
import { SankeyChartComponent } from './sankey-chart';

const data: SankeyInput = {
  left: [
    { key: 'a', label: 'Harborside Nursing', slot: 1, pattern: 'solid' },
    { key: 'b', label: 'Career Site', slot: 1, pattern: 'solid' },
  ],
  right: [
    { key: 'x', label: 'Rejected early', slot: 8, pattern: 'cross' },
    { key: 'y', label: 'Screened', slot: 1, pattern: 'solid' },
    { key: 'z', label: 'Placed', slot: 3, pattern: 'stripes' },
  ],
  links: [
    { source: 'a', target: 'x', value: 6 },
    { source: 'a', target: 'z', value: 2 },
    { source: 'b', target: 'y', value: 10 },
    { source: 'b', target: 'z', value: 2 },
  ],
};

describe('SankeyChartComponent', () => {
  let fixture: ComponentFixture<SankeyChartComponent>;
  const el = () => fixture.nativeElement as HTMLElement;
  const ribbon = (key: string) => el().querySelector(`[data-testid="sankey-ribbon-${key}"]`) as SVGGElement;
  const ribbons = () => Array.from(el().querySelectorAll('.sankey__ribbon')) as SVGGElement[];

  function create(input: SankeyInput = data) {
    TestBed.configureTestingModule({ imports: [SankeyChartComponent] });
    fixture = TestBed.createComponent(SankeyChartComponent);
    fixture.componentRef.setInput('data', input);
    fixture.componentRef.setInput('chartTitle', "Where each source's applications ended up");
    fixture.componentRef.setInput('summary', 'Twenty tickets applied.');
    fixture.detectChanges();
    return fixture.componentInstance;
  }

  it('shows the one-sentence summary as text and as the SVG description', () => {
    create();

    expect(el().querySelector('[data-testid="sankey-summary"]')?.textContent).toContain('Twenty tickets applied.');
    expect(el().querySelector('desc')?.textContent).toContain('Twenty tickets applied.');
    expect(el().querySelector('title')?.textContent).toContain('applications ended up');
  });

  it('draws one ribbon per flow, each with a full aria-label (the count and both percentages in words)', () => {
    create();

    expect(ribbons().length).toBe(4);
    const a = ribbon('a>x');
    expect(a.getAttribute('role')).toBe('img');
    expect(a.getAttribute('aria-label')).toBe('Harborside Nursing to Rejected early: 6 tickets, 75.0% of Harborside Nursing, 100.0% of everyone who ended at Rejected early.');
  });

  it('prints every bar with its name and count, so the flows never rely on colour alone', () => {
    create();

    expect(el().querySelector('[data-testid="sankey-left-a"] text')?.textContent?.replace(/\s+/g, ' ').trim()).toBe('Harborside Nursing 8');
    expect(el().querySelector('[data-testid="sankey-right-z"] text')?.textContent?.replace(/\s+/g, ' ').trim()).toBe('Placed 4');
    // The outcomes other than the plain one carry a texture: on the bar and on the ribbons that end at it.
    expect(el().querySelectorAll('.sankey__bar-pattern').length).toBe(2);
    expect(el().querySelectorAll('.sankey__ribbon-pattern').length).toBe(3);
  });

  it('truncates a long label beside the bar and keeps the whole name in the bar title', () => {
    create({
      ...data,
      left: [{ key: 'a', label: 'Harborside Nursing (harborsidenursing.example)', slot: 1, pattern: 'solid' }, data.left[1]],
    });

    const group = el().querySelector('[data-testid="sankey-left-a"]')!;
    expect(group.querySelector('text')?.textContent).toContain('…');
    expect(group.querySelector('title')?.textContent).toContain('Harborside Nursing (harborsidenursing.example)');
  });

  it('has a single tab stop: the first ribbon, then wherever focus last was', () => {
    const c = create();

    expect(ribbons().map((r) => r.getAttribute('tabindex'))).toEqual(['0', '-1', '-1', '-1']);
    c.onFocus('b>z');
    c.onFocus('b>z');
    fixture.detectChanges();
    expect(ribbons().map((r) => r.getAttribute('tabindex'))).toEqual(['-1', '-1', '-1', '0']);
  });

  it('moves between ribbons with the arrow keys, Home and End, and does nothing for other keys', () => {
    create();
    const focused: number[] = [];
    ribbons().forEach((r, i) => ((r as unknown as { focus: () => void }).focus = () => focused.push(i)));
    const press = (from: number, key: string) => {
      const event = new KeyboardEvent('keydown', { key, cancelable: true });
      ribbons()[from].dispatchEvent(event);
      return event.defaultPrevented;
    };

    expect(press(0, 'ArrowRight')).toBe(true);
    expect(press(1, 'ArrowDown')).toBe(true);
    expect(press(3, 'ArrowRight')).toBe(true); // stays on the last
    expect(press(2, 'ArrowLeft')).toBe(true);
    expect(press(2, 'ArrowUp')).toBe(true);
    expect(press(1, 'End')).toBe(true);
    expect(press(2, 'Home')).toBe(true);
    expect(press(2, 'a')).toBe(false);

    expect(focused).toEqual([1, 2, 3, 1, 1, 3, 0]);
  });

  it('shows a tooltip with the number and the percentage while a ribbon is hovered or focused, and dims the others', () => {
    create();
    expect(el().querySelector('[data-testid="sankey-tooltip"]')).toBeNull();

    ribbon('b>y').dispatchEvent(new Event('pointerenter'));
    fixture.detectChanges();

    const tip = el().querySelector('[data-testid="sankey-tooltip"]')!;
    expect(tip.textContent).toContain('Career Site to Screened');
    expect(tip.textContent).toContain('10');
    expect(tip.textContent).toContain('83.3% of Career Site');
    expect(tip.textContent).toContain('100.0% of all who ended at Screened');
    expect(ribbon('b>y').classList.contains('sankey__ribbon--active')).toBe(true);
    expect(el().querySelector('.sankey__ribbons--active')).not.toBeNull();

    ribbon('b>y').dispatchEvent(new Event('pointerleave'));
    fixture.detectChanges();
    expect(el().querySelector('[data-testid="sankey-tooltip"]')).toBeNull();

    ribbon('a>z').dispatchEvent(new Event('focus'));
    fixture.detectChanges();
    expect(el().querySelector('[data-testid="sankey-tooltip"]')?.textContent).toContain('Harborside Nursing to Placed');
  });

  it('hides the tooltip on Escape and on blur', () => {
    create();
    ribbon('a>x').dispatchEvent(new Event('focus'));
    fixture.detectChanges();
    expect(el().querySelector('[data-testid="sankey-tooltip"]')).not.toBeNull();

    ribbon('a>x').dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape' }));
    fixture.detectChanges();
    expect(el().querySelector('[data-testid="sankey-tooltip"]')).toBeNull();

    ribbon('a>x').dispatchEvent(new Event('focus'));
    ribbon('a>x').dispatchEvent(new Event('blur'));
    fixture.detectChanges();
    expect(el().querySelector('[data-testid="sankey-tooltip"]')).toBeNull();
  });

  it('replaces the diagram with a sentence when nothing flows', () => {
    create({ ...data, links: [] });

    expect(el().querySelector('[data-testid="sankey-empty"]')?.textContent).toContain('Nothing to chart');
    expect(el().querySelector('svg')).toBeNull();
    expect(el().querySelector('[data-testid="sankey-summary"]')).not.toBeNull();
  });
});
