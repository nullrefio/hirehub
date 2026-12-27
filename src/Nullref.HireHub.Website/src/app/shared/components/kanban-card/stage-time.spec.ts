import { BoardStageTimeStateConstants } from '../../../api/models/board-stage-time-state-constants';
import { stageTimeFilledDots, stageTimeStateLabel, stageTimeText, stageTimeTitle } from './stage-time';

describe('stage-time helpers', () => {
  it('fills min(5, ceil(5 * days / target)) dots', () => {
    expect(stageTimeFilledDots(0, 3)).toBe(0);
    expect(stageTimeFilledDots(1, 3)).toBe(2); // ceil(1.67)
    expect(stageTimeFilledDots(3, 3)).toBe(5);
    expect(stageTimeFilledDots(6, 3)).toBe(5); // capped
    expect(stageTimeFilledDots(1, 10)).toBe(1); // partial: ceil(0.5)
    expect(stageTimeFilledDots(4, 10)).toBe(2);
  });

  it('has no dots without a usable target', () => {
    expect(stageTimeFilledDots(5, null)).toBe(0);
    expect(stageTimeFilledDots(5, undefined)).toBe(0);
    expect(stageTimeFilledDots(5, 0)).toBe(0);
  });

  it('writes the days as text and the tooltip with stage and target', () => {
    expect(stageTimeText(3)).toBe('3d');
    expect(stageTimeText(-1)).toBe('0d');
    expect(stageTimeTitle(6, 3, 'Phone screen')).toBe('6 days in Phone screen (target 3)');
    expect(stageTimeTitle(1, 3, 'Phone screen')).toBe('1 day in Phone screen (target 3)');
    expect(stageTimeTitle(4, null, 'Offer')).toBe('4 days in Offer (no target)');
    expect(stageTimeTitle(2, 5, '')).toBe('2 days in this stage (target 5)');
  });

  it('names every state in words', () => {
    const labels = Object.values(BoardStageTimeStateConstants).map(stageTimeStateLabel);
    expect(labels).toEqual(['No target', 'Within target', 'At target', 'Over target']);
  });
});
