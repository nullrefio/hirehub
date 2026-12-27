import { BAR_BASELINE, StackedBarCategory, StackedBarSeries, barAriaLabel, buildStackedBars, layoutBars, yForCount } from './stacked-bar-model';

const series: StackedBarSeries[] = [
  { key: 'a', label: 'Licence', slot: 1, pattern: 'solid' },
  { key: 'b', label: 'Life support', slot: 2, pattern: 'stripes' },
  { key: 'c', label: 'Health', slot: 3, pattern: 'dots' },
];
const cat = (key: string, values: number[], extra: Partial<StackedBarCategory> = {}): StackedBarCategory => ({ key, label: key, values, description: `Bar ${key}`, ...extra });

describe('stacked bar model', () => {
  it('totals each bar across the series and scales the axis to the tallest', () => {
    const model = buildStackedBars(series, [cat('x', [1, 2, 3]), cat('y', [0, 0, 4]), cat('z', [0, 0, 0])]);

    expect(model.totals).toEqual([6, 4, 0]);
    expect(model.yMax).toBe(6);
    expect(model.yTicks[0]).toBe(0);
    expect(model.yTicks.at(-1)).toBe(model.yMax);
    expect(model.isEmpty).toBe(false);
  });

  it('is empty when every count is zero, with a usable 0..1 axis', () => {
    const model = buildStackedBars(series, [cat('x', [0, 0, 0]), cat('y', [0, 0, 0])]);

    expect(model.isEmpty).toBe(true);
    expect(model.yMax).toBe(1);
  });

  it('treats a missing count as zero', () => {
    expect(buildStackedBars(series, [cat('x', [2])]).totals).toEqual([2]);
  });

  it('stacks the series bottom to top, skips a zero count and reaches the bar total at the top', () => {
    const model = buildStackedBars(series, [cat('x', [2, 0, 3])]);
    const [bar] = layoutBars(model);

    expect(bar.segments.map((s) => s.seriesIndex)).toEqual([0, 2]);
    const [first, second] = bar.segments;
    // The first series sits on the axis, the next one starts where it ends.
    expect(first.y + first.height).toBeCloseTo(BAR_BASELINE, 0);
    expect(second.y + second.height).toBeCloseTo(first.y, 0);
    expect(bar.topY).toBeCloseTo(yForCount(5, model.yMax), 0);
    expect(bar.total).toBe(5);
  });

  it('prints a count inside a segment only when it is tall enough', () => {
    const model = buildStackedBars(series, [cat('x', [1, 0, 0]), cat('y', [40, 0, 0])]);
    const bars = layoutBars(model);

    expect(bars[0].segments[0].showValue).toBe(false);
    expect(bars[1].segments[0].showValue).toBe(true);
  });

  it('lays the bars out left to right inside the plot, one clickable slot each', () => {
    const bars = layoutBars(buildStackedBars(series, [cat('a', [1, 0, 0]), cat('b', [1, 0, 0]), cat('c', [1, 0, 0])]));

    expect(bars.map((b) => b.index)).toEqual([0, 1, 2]);
    expect(bars[1].slotX).toBeGreaterThan(bars[0].slotX);
    expect(bars[0].slotX + bars[0].slotWidth).toBeCloseTo(bars[1].slotX, 0);
    bars.forEach((b) => {
      expect(b.centerX).toBeGreaterThan(b.slotX);
      expect(b.centerX).toBeLessThan(b.slotX + b.slotWidth);
    });
  });

  it('has no bars for no categories', () => {
    expect(layoutBars(buildStackedBars(series, []))).toEqual([]);
  });

  it('writes the aria label as description, total, every series count and the action', () => {
    const model = buildStackedBars(series, [cat('x', [1, 0, 2], { description: 'Week of 12 Oct to 18 Oct' })]);

    expect(barAriaLabel(model, 0, false, 'credentials')).toBe(
      'Week of 12 Oct to 18 Oct: 3 credentials. Licence 1, Life support 0, Health 2. Press to filter the table to this bar.',
    );
    expect(barAriaLabel(model, 0, true, 'credentials')).toContain('Selected. Press to show everything again.');
  });
});
