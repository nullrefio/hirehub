/**
 * Chunk 55c: the pure layout behind the two-column Sankey diagram (no Angular, no DOM), so it is unit tested on its own. The component only draws what these functions return.
 *
 * Two columns only, so the layout is simple: each column is a stack of node bars whose height is proportional to the tickets that pass through it, and every link is a cubic Bezier ribbon from a
 * slot on the left bar to a slot on the right bar. The slots are ordered by the other end's position (a left bar's ribbons leave top to bottom in the order of the right-hand bars; a right bar's ribbons
 * arrive in the order of the left-hand bars), which is what keeps ribbons from crossing each other at a bar.
 *
 * A node or link with a value of zero is left out. A link thinner than {@link MIN_RIBBON} is drawn that thick so a single ticket is still a visible, focusable ribbon; the number in its label is always the true count.
 */

/** Fill patterns drawn over a colour, so a node and its ribbons are told apart by texture as well as hue. */
export type SankeyPattern = 'solid' | 'stripes' | 'dots' | 'cross';

export interface SankeyNodeInput {
  key: string;
  label: string;
  /** Second line under the label, e.g. "24 tickets". */
  sublabel?: string;
  /** 1..8, the `--chart-series-N` colour token (right-hand nodes; left nodes are neutral and ignore it). */
  slot: number;
  pattern: SankeyPattern;
}

export interface SankeyLinkInput {
  /** Key of a left node. */
  source: string;
  /** Key of a right node. */
  target: string;
  value: number;
}

export interface SankeyInput {
  left: SankeyNodeInput[];
  right: SankeyNodeInput[];
  links: SankeyLinkInput[];
}

/** Plot box in viewBox units; the SVG scales to its container. Labels sit in the left and right margins. */
export const SANKEY_WIDTH = 780;
export const SANKEY_MARGIN = { top: 14, right: 150, bottom: 14, left: 210 };
export const NODE_WIDTH = 14;
export const NODE_GAP = 12;
/** Height the tallest column is scaled to (before gaps and thin-ribbon padding). */
export const SANKEY_PLOT_HEIGHT = 340;
export const MIN_RIBBON = 3;

export interface SankeyNodeLayout {
  key: string;
  side: 'left' | 'right';
  index: number;
  label: string;
  sublabel: string;
  /** Tickets through this node. */
  value: number;
  slot: number;
  pattern: SankeyPattern;
  x: number;
  y: number;
  width: number;
  height: number;
  /** Where the label goes: beside the bar, anchored away from the diagram. */
  labelX: number;
  labelY: number;
  anchor: 'start' | 'end';
}

export interface SankeyRibbonLayout {
  key: string;
  source: string;
  target: string;
  sourceLabel: string;
  targetLabel: string;
  value: number;
  /** Share of the source node's tickets, 0..1. */
  shareOfSource: number;
  /** Share of the target node's tickets, 0..1. */
  shareOfTarget: number;
  /** The closed outline of the ribbon. */
  path: string;
  /** Colour token and pattern of the target node (ribbons take the outcome's colour). */
  slot: number;
  pattern: SankeyPattern;
  /** Middle of the ribbon, for placing a tooltip. */
  midX: number;
  midY: number;
  thickness: number;
}

export interface SankeyLayout {
  width: number;
  height: number;
  left: SankeyNodeLayout[];
  right: SankeyNodeLayout[];
  ribbons: SankeyRibbonLayout[];
  /** Tickets that flow through the diagram (the sum of the link values that were drawn). */
  total: number;
  isEmpty: boolean;
}

const round = (n: number) => Math.round(n * 10) / 10;

/** The closed cubic Bezier outline of a ribbon from the left bar's right edge to the right bar's left edge. */
export function ribbonPath(x0: number, x1: number, y0Top: number, y0Bottom: number, y1Top: number, y1Bottom: number): string {
  const mid = (x0 + x1) / 2;
  return [
    `M${round(x0)},${round(y0Top)}`,
    `C${round(mid)},${round(y0Top)} ${round(mid)},${round(y1Top)} ${round(x1)},${round(y1Top)}`,
    `L${round(x1)},${round(y1Bottom)}`,
    `C${round(mid)},${round(y1Bottom)} ${round(mid)},${round(y0Bottom)} ${round(x0)},${round(y0Bottom)}`,
    'Z',
  ].join(' ');
}

export function layoutSankey(input: SankeyInput): SankeyLayout {
  const leftKnown = new Set(input.left.map((n) => n.key));
  const rightKnown = new Set(input.right.map((n) => n.key));
  // A link needs a value and both of its ends; a node nobody flows through is left out. Input order is display order.
  const drawn = input.links.filter((l) => l.value > 0 && leftKnown.has(l.source) && rightKnown.has(l.target));
  const leftIn = input.left.filter((n) => drawn.some((l) => l.source === n.key));
  const rightIn = input.right.filter((n) => drawn.some((l) => l.target === n.key));

  if (drawn.length === 0) {
    return { width: SANKEY_WIDTH, height: SANKEY_MARGIN.top + SANKEY_MARGIN.bottom, left: [], right: [], ribbons: [], total: 0, isEmpty: true };
  }

  const leftTotal = (key: string) => drawn.filter((l) => l.source === key).reduce((sum, l) => sum + l.value, 0);
  const rightTotal = (key: string) => drawn.filter((l) => l.target === key).reduce((sum, l) => sum + l.value, 0);
  const total = drawn.reduce((sum, l) => sum + l.value, 0);

  const maxColumn = Math.max(
    leftIn.reduce((sum, n) => sum + leftTotal(n.key), 0),
    rightIn.reduce((sum, n) => sum + rightTotal(n.key), 0),
  );
  const gaps = Math.max(leftIn.length, rightIn.length) - 1;
  const scale = Math.max(SANKEY_PLOT_HEIGHT - gaps * NODE_GAP, SANKEY_PLOT_HEIGHT / 4) / maxColumn;
  const thicknessOf = (value: number) => Math.max(value * scale, MIN_RIBBON);

  // Ribbon thickness first, so a bar is exactly as tall as the ribbons stacked on it.
  const heightOfLeft = (key: string) => drawn.filter((l) => l.source === key).reduce((sum, l) => sum + thicknessOf(l.value), 0);
  const heightOfRight = (key: string) => drawn.filter((l) => l.target === key).reduce((sum, l) => sum + thicknessOf(l.value), 0);

  const leftX = SANKEY_MARGIN.left;
  const rightX = SANKEY_WIDTH - SANKEY_MARGIN.right - NODE_WIDTH;

  const place = (list: SankeyNodeInput[], side: 'left' | 'right'): SankeyNodeLayout[] => {
    let y = SANKEY_MARGIN.top;
    return list.map((n, index) => {
      const height = side === 'left' ? heightOfLeft(n.key) : heightOfRight(n.key);
      const value = side === 'left' ? leftTotal(n.key) : rightTotal(n.key);
      const node: SankeyNodeLayout = {
        key: n.key,
        side,
        index,
        label: n.label,
        sublabel: n.sublabel ?? '',
        value,
        slot: n.slot,
        pattern: n.pattern,
        x: side === 'left' ? leftX : rightX,
        y: round(y),
        width: NODE_WIDTH,
        height: round(height),
        labelX: side === 'left' ? leftX - 8 : rightX + NODE_WIDTH + 8,
        labelY: round(y + height / 2),
        anchor: side === 'left' ? 'end' : 'start',
      };
      y += height + NODE_GAP;
      return node;
    });
  };

  const left = place(leftIn, 'left');
  const right = place(rightIn, 'right');
  const leftByKey = new Map(left.map((n) => [n.key, n]));
  const rightByKey = new Map(right.map((n) => [n.key, n]));

  // Slots on each bar, ordered by the other end's position so ribbons do not cross at the bars.
  const sourceCursor = new Map(left.map((n) => [n.key, n.y]));
  const targetCursor = new Map(right.map((n) => [n.key, n.y]));
  const ordered = [...drawn].sort((a, b) => leftByKey.get(a.source)!.index - leftByKey.get(b.source)!.index || rightByKey.get(a.target)!.index - rightByKey.get(b.target)!.index);

  const slotOf = new Map<string, { y0: number; y1: number; thickness: number }>();
  // Left bars: walk each bar's links in right-hand order.
  for (const link of ordered) {
    const thickness = thicknessOf(link.value);
    const y0 = sourceCursor.get(link.source)!;
    sourceCursor.set(link.source, y0 + thickness);
    slotOf.set(`${link.source}>${link.target}`, { y0, y1: 0, thickness });
  }

  // Right bars: walk each bar's links in left-hand order.
  const byTarget = [...drawn].sort((a, b) => rightByKey.get(a.target)!.index - rightByKey.get(b.target)!.index || leftByKey.get(a.source)!.index - leftByKey.get(b.source)!.index);
  for (const link of byTarget) {
    const y1 = targetCursor.get(link.target)!;
    targetCursor.set(link.target, y1 + thicknessOf(link.value));
    slotOf.get(`${link.source}>${link.target}`)!.y1 = y1;
  }

  const x0 = leftX + NODE_WIDTH;
  const x1 = rightX;
  const ribbons: SankeyRibbonLayout[] = ordered.map((link) => {
    const slot = slotOf.get(`${link.source}>${link.target}`)!;
    const from = leftByKey.get(link.source)!;
    const to = rightByKey.get(link.target)!;
    return {
      key: `${link.source}>${link.target}`,
      source: link.source,
      target: link.target,
      sourceLabel: from.label,
      targetLabel: to.label,
      value: link.value,
      shareOfSource: link.value / from.value,
      shareOfTarget: link.value / to.value,
      path: ribbonPath(x0, x1, slot.y0, slot.y0 + slot.thickness, slot.y1, slot.y1 + slot.thickness),
      slot: to.slot,
      pattern: to.pattern,
      midX: round((x0 + x1) / 2),
      midY: round((slot.y0 + slot.y1 + slot.thickness) / 2),
      thickness: round(slot.thickness),
    };
  });

  const bottom = Math.max(...[...left, ...right].map((n) => n.y + n.height));
  return { width: SANKEY_WIDTH, height: Math.ceil(bottom + SANKEY_MARGIN.bottom), left, right, ribbons, total, isEmpty: false };
}

/** "12.5%" for a share between 0 and 1. */
export function formatShare(share: number): string {
  return `${(share * 100).toFixed(1)}%`;
}

/** The screen-reader label of one ribbon: the count and both shares, in words. */
export function ribbonAriaLabel(ribbon: SankeyRibbonLayout, noun = 'tickets'): string {
  const count = `${ribbon.value} ${ribbon.value === 1 ? noun.replace(/s$/, '') : noun}`;
  return `${ribbon.sourceLabel} to ${ribbon.targetLabel}: ${count}, ${formatShare(ribbon.shareOfSource)} of ${ribbon.sourceLabel}, ${formatShare(ribbon.shareOfTarget)} of everyone who ended at ${ribbon.targetLabel}.`;
}

/** Shortens a label to at most `max` characters with an ellipsis; the full text stays in the label for assistive technology. */
export function truncateLabel(text: string, max: number): string {
  return text.length <= max ? text : `${text.slice(0, Math.max(1, max - 1)).trimEnd()}…`;
}
