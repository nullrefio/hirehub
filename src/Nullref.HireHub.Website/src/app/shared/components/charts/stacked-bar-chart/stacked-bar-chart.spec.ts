import { ComponentFixture, TestBed } from '@angular/core/testing';
import { StackedBarCategory, StackedBarSeries, buildStackedBars } from '../stacked-bar-model';
import { StackedBarChartComponent } from './stacked-bar-chart';

const series: StackedBarSeries[] = [
  { key: 'a', label: 'Licence', slot: 1, pattern: 'solid' },
  { key: 'b', label: 'Life support', slot: 2, pattern: 'stripes' },
  { key: 'c', label: 'Health', slot: 3, pattern: 'dots' },
  { key: 'd', label: 'Other', slot: 4, pattern: 'cross' },
];
const cat = (key: string, values: number[], extra: Partial<StackedBarCategory> = {}): StackedBarCategory => ({ key, label: key, values, description: `Bar ${key}`, ...extra });

describe('StackedBarChartComponent', () => {
  let fixture: ComponentFixture<StackedBarChartComponent>;
  const el = () => fixture.nativeElement as HTMLElement;

  function create(categories: StackedBarCategory[], selectedKey: string | null = null) {
    TestBed.configureTestingModule({ imports: [StackedBarChartComponent] });
    fixture = TestBed.createComponent(StackedBarChartComponent);
    fixture.componentRef.setInput('model', buildStackedBars(series, categories));
    fixture.componentRef.setInput('chartTitle', 'Credentials per week');
    fixture.componentRef.setInput('summary', 'Six credentials expire.');
    fixture.componentRef.setInput('noun', 'credentials');
    fixture.componentRef.setInput('selectedKey', selectedKey);
    fixture.detectChanges();
    return fixture.componentInstance;
  }

  const bar = (key: string) => el().querySelector(`[data-testid="sbc-bar-${key}"]`) as SVGGElement;

  it('shows the one-sentence summary as text and as the SVG description', () => {
    create([cat('x', [1, 2, 0, 3])]);

    expect(el().querySelector('[data-testid="sbc-summary"]')?.textContent).toContain('Six credentials expire.');
    expect(el().querySelector('desc')?.textContent).toContain('Six credentials expire.');
    expect(el().querySelector('title')?.textContent).toContain('Credentials per week');
  });

  it('draws one button per bar with a full aria-label, never colour alone', () => {
    create([cat('x', [1, 2, 0, 3], { description: 'Week of 5 Oct to 11 Oct' }), cat('y', [0, 0, 0, 1])]);

    const x = bar('x');
    expect(x.getAttribute('role')).toBe('button');
    expect(x.getAttribute('aria-pressed')).toBe('false');
    expect(x.getAttribute('aria-label')).toBe(
      'Week of 5 Oct to 11 Oct: 6 credentials. Licence 1, Life support 2, Health 0, Other 3. Press to filter the table to this bar.',
    );
    // Counts are printed on the chart: the bar total, and each segment tall enough to hold one.
    expect(x.querySelector('.sbc__total')?.textContent?.trim()).toBe('6');
    expect(Array.from(x.querySelectorAll('.sbc__value')).map((t) => t.textContent?.trim())).toContain('3');
  });

  it('textures every series but the first, and the legend lists each with its total', () => {
    create([cat('x', [1, 2, 0, 3]), cat('y', [1, 0, 4, 0])]);

    // Licence is solid; life support (stripes), health (dots) and other (cross) get a texture over their colour: 2 + 1 textured segments here.
    expect(el().querySelectorAll('.sbc__segment-pattern').length).toBe(3);
    const legend = Array.from(el().querySelectorAll('[data-testid="sbc-legend"] li')).map((li) =>
      Array.from(li.querySelectorAll('span')).map((s) => s.textContent?.trim()),
    );
    expect(legend).toEqual([['Licence', '2'], ['Life support', '2'], ['Health', '4'], ['Other', '3']]);
    // Every legend swatch except the solid one is textured too.
    expect(el().querySelectorAll('[data-testid="sbc-legend"] rect[fill^="url"]').length).toBe(3);
  });

  it('emits the bar key on click, and null when the selected bar is clicked again', () => {
    const c = create([cat('x', [1, 0, 0, 0]), cat('y', [2, 0, 0, 0])]);
    const emitted: (string | null)[] = [];
    c.barSelect.subscribe((k) => emitted.push(k));

    bar('y').dispatchEvent(new Event('click'));
    fixture.componentRef.setInput('selectedKey', 'y');
    fixture.detectChanges();
    expect(bar('y').getAttribute('aria-pressed')).toBe('true');
    expect(bar('y').getAttribute('aria-label')).toContain('Selected.');
    bar('y').dispatchEvent(new Event('click'));

    expect(emitted).toEqual(['y', null]);
  });

  it('selects with Enter and Space and moves between bars with the arrow keys', () => {
    const c = create([cat('x', [1, 0, 0, 0]), cat('y', [2, 0, 0, 0]), cat('z', [3, 0, 0, 0])]);
    const emitted: (string | null)[] = [];
    c.barSelect.subscribe((k) => emitted.push(k));
    const focused: string[] = [];
    for (const key of ['x', 'y', 'z']) (bar(key) as unknown as { focus: () => void }).focus = () => focused.push(key);

    bar('x').dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter' }));
    bar('x').dispatchEvent(new KeyboardEvent('keydown', { key: ' ' }));
    bar('x').dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowRight' }));
    bar('y').dispatchEvent(new KeyboardEvent('keydown', { key: 'End' }));
    bar('z').dispatchEvent(new KeyboardEvent('keydown', { key: 'Home' }));
    bar('x').dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowLeft' }));

    expect(focused).toEqual(['y', 'z', 'x', 'x']);
    expect(emitted).toEqual(['x', 'x']);
  });

  it('marks the current bar with a triangle and bold label, and draws a divider where asked', () => {
    create([cat('exp', [1, 0, 0, 0], { dividerAfter: true }), cat('now', [1, 0, 0, 0], { marked: true, sublabel: 'this week' })]);

    expect(bar('now').querySelector('.sbc__now')).not.toBeNull();
    expect(bar('exp').querySelector('.sbc__now')).toBeNull();
    expect(bar('now').querySelector('.sbc__label--marked')).not.toBeNull();
    expect(bar('now').textContent).toContain('this week');
    expect(el().querySelectorAll('.sbc__divider').length).toBe(1);
  });

  it('replaces the chart with a sentence when every count is zero', () => {
    create([cat('x', [0, 0, 0, 0])]);

    expect(el().querySelector('[data-testid="sbc-empty"]')?.textContent).toContain('no credentials');
    expect(el().querySelector('svg')).toBeNull();
  });

  it('toggles a data table with the same numbers', () => {
    create([cat('x', [1, 2, 0, 3], { description: 'Week of 5 Oct to 11 Oct' })]);
    expect(el().querySelector('[data-testid="sbc-table"]')).toBeNull();

    (el().querySelector('[data-testid="sbc-table-toggle"]') as HTMLButtonElement).click();
    fixture.detectChanges();

    const rows = Array.from(el().querySelectorAll('[data-testid="sbc-table"] tbody tr')).map((r) =>
      Array.from(r.querySelectorAll('th,td')).map((c) => c.textContent?.trim()),
    );
    expect(rows).toEqual([['Week of 5 Oct to 11 Oct', '1', '2', '0', '3', '6']]);
    expect((el().querySelector('[data-testid="sbc-table-toggle"]') as HTMLButtonElement).getAttribute('aria-expanded')).toBe('true');
  });
});
