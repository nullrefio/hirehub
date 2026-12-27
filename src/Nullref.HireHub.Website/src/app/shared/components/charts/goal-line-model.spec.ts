import { goalKeyText, goalNumber, horizontalGoalLine, isGoalValue, scaleMaxWithGoal, verticalGoalLine } from './goal-line-model';

describe('goal-line-model', () => {
  const box = { left: 40, right: 700, top: 12, bottom: 272 };
  const toY = (v: number) => 272 - v * 20; // 0 -> 272, 13 -> 12

  it('accepts only a finite number above zero as a goal', () => {
    expect([5, 0.5].every((v) => isGoalValue(v))).toBe(true);
    expect([0, -1, NaN, Infinity, null, undefined].some((v) => isGoalValue(v))).toBe(false);
  });

  it('widens an axis to hold the goal, never narrows it', () => {
    expect(scaleMaxWithGoal(6, 10)).toBe(10);
    expect(scaleMaxWithGoal(12, 10)).toBe(12);
    expect(scaleMaxWithGoal(6, null)).toBe(6);
    expect(scaleMaxWithGoal(6, 0)).toBe(6);
  });

  it('draws a horizontal line across the plot with its label at the right end, above the line', () => {
    const g = horizontalGoalLine({ value: 5, label: 'Target 5 d', toY, ...box })!;
    expect(g).toMatchObject({ orientation: 'horizontal', value: 5, label: 'Target 5 d', offScale: false, showLabel: true, x1: 40, x2: 700, y1: 172, y2: 172, anchor: 'end', labelX: 700, labelY: 167 });
  });

  it('puts the label below the line on request, or when the line sits at the top of the plot', () => {
    expect(horizontalGoalLine({ value: 5, label: 'T', toY, ...box, side: 'below' })!.labelY).toBe(185);
    expect(horizontalGoalLine({ value: 13, label: 'T', toY, ...box })!.labelY).toBe(25);
  });

  it('can put the label at the left end', () => {
    const g = horizontalGoalLine({ value: 5, label: 'T', toY, ...box, align: 'start' })!;
    expect(g).toMatchObject({ anchor: 'start', labelX: 44 });
  });

  it('pins a goal outside the plot to its edge and says so in the label', () => {
    const g = horizontalGoalLine({ value: 40, label: 'Target 40 d', toY, ...box })!;
    expect(g.y1).toBe(12);
    expect(g.offScale).toBe(true);
    expect(g.label).toBe('Target 40 d (off the scale)');
  });

  it('draws nothing without a usable goal', () => {
    expect(horizontalGoalLine({ value: null, label: 'T', toY, ...box })).toBeNull();
    expect(horizontalGoalLine({ value: 0, label: 'T', toY, ...box })).toBeNull();
    expect(verticalGoalLine({ value: undefined, label: 'T', toX: (v) => v, ...box })).toBeNull();
  });

  it('draws a vertical line for a bar chart, label centred above it, and can leave the words to the chart', () => {
    const g = verticalGoalLine({ value: 10, label: 'target 10', toX: (v) => 40 + v * 10, left: 40, right: 700, top: 20, bottom: 32, showLabel: false })!;
    expect(g).toMatchObject({ orientation: 'vertical', x1: 140, x2: 140, y1: 20, y2: 32, labelX: 140, labelY: 17, anchor: 'middle', showLabel: false, offScale: false });
    const off = verticalGoalLine({ value: 1000, label: 'target 1000', toX: (v) => 40 + v * 10, left: 40, right: 700, top: 20, bottom: 32 })!;
    expect(off).toMatchObject({ x1: 700, offScale: true });
    expect(off.label).toContain('off the scale');
  });

  it('writes numbers and the caption in words', () => {
    expect(goalNumber(10)).toBe('10');
    expect(goalNumber(42.857)).toBe('42.86');
    expect(goalKeyText('target 10 a week')).toBe('Dashed line: target 10 a week');
  });
});
