import { TourPlacement } from './tour.model';

export interface PlacedBox {
  top: number;
  left: number;
  placement: TourPlacement;
}

const OPPOSITE: Record<TourPlacement, TourPlacement> = { top: 'bottom', bottom: 'top', left: 'right', right: 'left' };

/**
 * Positions a `width` x `height` box (viewport/fixed coordinates) beside `anchor` on the preferred
 * side, flipping to the opposite side when it does not fit, then clamps it inside the viewport.
 * Shared by the hint popover and the tour card.
 */
export function placeBeside(
  anchor: { top: number; left: number; bottom: number; right: number; width: number; height: number },
  width: number,
  height: number,
  preferred: TourPlacement = 'bottom',
  gap = 8,
  margin = 8,
): PlacedBox {
  const vw = window.innerWidth;
  const vh = window.innerHeight;
  const fits = (p: TourPlacement): boolean => {
    switch (p) {
      case 'bottom':
        return anchor.bottom + gap + height <= vh - margin;
      case 'top':
        return anchor.top - gap - height >= margin;
      case 'right':
        return anchor.right + gap + width <= vw - margin;
      case 'left':
        return anchor.left - gap - width >= margin;
    }
  };
  const placement = fits(preferred) || !fits(OPPOSITE[preferred]) ? preferred : OPPOSITE[preferred];

  let top: number;
  let left: number;
  if (placement === 'top' || placement === 'bottom') {
    top = placement === 'bottom' ? anchor.bottom + gap : anchor.top - gap - height;
    left = anchor.left + anchor.width / 2 - width / 2;
  } else {
    left = placement === 'right' ? anchor.right + gap : anchor.left - gap - width;
    top = anchor.top + anchor.height / 2 - height / 2;
  }
  const clamp = (v: number, max: number) => Math.max(margin, Math.min(v, Math.max(margin, max - margin)));
  return { top: clamp(top, vh - height), left: clamp(left, vw - width), placement };
}
