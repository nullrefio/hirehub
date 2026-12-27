import { stageLimitView } from './stage-limit';

describe('stageLimitView', () => {
  it('has no state without limits and reads as before', () => {
    expect(stageLimitView('Interview', 4, null, null)).toEqual({ state: 'none', text: '4', title: '4 in Interview', hint: '' });
    expect(stageLimitView('Interview', 0, undefined, undefined).state).toBe('none');
  });

  it('shows count / max when a maximum is set and the column is within it', () => {
    const v = stageLimitView('Interview', 3, null, 3);
    expect(v.state).toBe('ok');
    expect(v.text).toBe('3 / 3');
    expect(v.title).toBe('3 in Interview, limit 3');
    expect(v.hint).toBe('');
  });

  it('is over when the count exceeds the maximum, with the tooltip the plan asks for and a written hint', () => {
    const v = stageLimitView('Interview', 4, null, 3);
    expect(v.state).toBe('over');
    expect(v.text).toBe('4 / 3');
    expect(v.title).toBe('4 in Interview, limit 3 (over the limit)');
    expect(v.title.startsWith('4 in Interview, limit 3')).toBe(true);
    expect(v.hint).toBe('Over limit');
  });

  it('is under when the count is below the minimum, keeping a plain count with no maximum', () => {
    const v = stageLimitView('Offer', 1, 2, null);
    expect(v.state).toBe('under');
    expect(v.text).toBe('1');
    expect(v.title).toBe('1 in Offer, minimum 2 (below the minimum)');
    expect(v.hint).toBe('Below minimum');
  });

  it('is ok exactly at the minimum and exactly at the maximum', () => {
    expect(stageLimitView('S', 2, 2, 5).state).toBe('ok');
    expect(stageLimitView('S', 5, 2, 5).state).toBe('ok');
    expect(stageLimitView('S', 1, 2, 5).state).toBe('under');
    expect(stageLimitView('S', 6, 2, 5).state).toBe('over');
  });

  it('treats 0 as a real limit', () => {
    expect(stageLimitView('S', 1, null, 0).state).toBe('over');
    expect(stageLimitView('S', 0, null, 0).state).toBe('ok');
    expect(stageLimitView('S', 0, 0, null).state).toBe('ok');
  });

  it('mentions both limits in the title when both are set', () => {
    expect(stageLimitView('Screen', 3, 2, 5).title).toBe('3 in Screen, limit 5, minimum 2');
  });
});
