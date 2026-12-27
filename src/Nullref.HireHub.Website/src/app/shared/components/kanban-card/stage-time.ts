import { BoardStageTimeStateConstants } from '../../../api/models/board-stage-time-state-constants';

/** How many dots the stage-time gauge has. */
export const STAGE_TIME_DOT_COUNT = 5;

/** Filled dots for a card: `min(5, ceil(5 * days / targetDays))`. Zero when the stage has no
 * target (the card then shows the plain "3d" text only) or when the card has just arrived. */
export function stageTimeFilledDots(days: number, targetDays: number | null | undefined): number {
  if (!targetDays || targetDays <= 0 || !(days > 0)) return 0;
  return Math.min(STAGE_TIME_DOT_COUNT, Math.ceil((STAGE_TIME_DOT_COUNT * days) / targetDays));
}

/** Short text shown next to (or instead of) the dots, e.g. "3d". Never colour-only. */
export function stageTimeText(days: number): string {
  return `${Math.max(0, Math.floor(days))}d`;
}

/** Tooltip: "6 days in Phone screen (target 3)". */
export function stageTimeTitle(
  days: number,
  targetDays: number | null | undefined,
  stageName: string | null | undefined,
): string {
  const d = Math.max(0, Math.floor(days));
  const unit = d === 1 ? 'day' : 'days';
  const where = stageName ? ` in ${stageName}` : ' in this stage';
  const target = targetDays && targetDays > 0 ? ` (target ${targetDays})` : ' (no target)';
  return `${d} ${unit}${where}${target}`;
}

/** The state as words, appended to the accessible label so colour is never the only signal. */
export function stageTimeStateLabel(state: BoardStageTimeStateConstants): string {
  switch (state) {
    case BoardStageTimeStateConstants.Within:
      return 'Within target';
    case BoardStageTimeStateConstants.AtTarget:
      return 'At target';
    case BoardStageTimeStateConstants.Over:
      return 'Over target';
    default:
      return 'No target';
  }
}
