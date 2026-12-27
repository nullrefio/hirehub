/**
 * Chunk 65b: the pure layout of a two-level treemap (a block per top-level node, a cell per child inside it). The layout is the squarified algorithm of Bruls, Huizing and van Wijk: items are placed in rows along the
 * short side of the free rectangle, and a row grows while its worst aspect ratio improves. The order is the order given (the caller sorts), so the same data always draws the same picture. Nodes with no positive value
 * cannot be drawn and are counted in `notDrawn`. A node's label is kept only when it fits. No Angular, no DOM.
 */

export const TREEMAP_WIDTH = 720;
export const TREEMAP_HEIGHT = 400;
const GAP = 2;
const HEADER = 16;
const CHAR_WIDTH = 5.6;

export interface TreemapNodeInput {
  key: string;
  label: string;
  value: number;
  /** A folded node ("Other ..."): drawn hatched, never a link. */
  isOther: boolean;
  href?: string | null;
  /** The words of the keyboard readout. */
  readout: string;
  /** A second line for a roomy cell, e.g. "$4,100 · 33%". */
  caption?: string;
  children?: readonly TreemapNodeInput[];
}

export interface TreemapRect {
  x: number;
  y: number;
  w: number;
  h: number;
}

export interface TreemapCell extends TreemapRect {
  /** Position in reading order over all cells (the keyboard order). */
  index: number;
  key: string;
  level: 1 | 2;
  parentKey: string | null;
  label: string;
  /** The label cut to the room it has, or '' when it does not fit. */
  text: string;
  /** The second line, or '' when there is no room. */
  caption: string;
  textX: number;
  textY: number;
  isOther: boolean;
  /** Which of the 8 series colours; the "Other" nodes use none. */
  series: number;
  /** Where Enter goes; for a facility cell, its client's page. */
  href: string | null;
  readout: string;
  /** A client block that holds facility cells; drawn as a frame with a header, not as a solid fill. */
  isFrame: boolean;
}

export interface TreemapLayout {
  isEmpty: boolean;
  width: number;
  height: number;
  cells: TreemapCell[];
  notDrawn: number;
}

/** Squarified layout of positive `values` in `rect`; the result has one rectangle per value, in the same order. */
export function squarify(values: readonly number[], rect: TreemapRect): TreemapRect[] {
  const total = values.reduce((a, b) => a + b, 0);
  const out: TreemapRect[] = values.map(() => ({ x: rect.x, y: rect.y, w: 0, h: 0 }));
  if (values.length === 0 || !(total > 0) || rect.w <= 0 || rect.h <= 0) return out;
  const areas = values.map((v) => (v / total) * rect.w * rect.h);
  let free = { ...rect };
  let start = 0;

  const worst = (row: number[], side: number): number => {
    const sum = row.reduce((a, b) => a + b, 0);
    const max = Math.max(...row);
    const min = Math.min(...row);
    return Math.max((side * side * max) / (sum * sum), (sum * sum) / (side * side * min));
  };

  while (start < areas.length) {
    const side = Math.min(free.w, free.h);
    let end = start + 1;
    while (end < areas.length && worst(areas.slice(start, end + 1), side) <= worst(areas.slice(start, end), side)) end++;
    const row = areas.slice(start, end);
    const sum = row.reduce((a, b) => a + b, 0);
    const last = end >= areas.length;
    if (free.w >= free.h) {
      // A column on the left of full height.
      const width = last ? free.w : sum / free.h;
      let y = free.y;
      row.forEach((a, i) => {
        const h = i === row.length - 1 ? free.y + free.h - y : a / width;
        out[start + i] = { x: free.x, y, w: width, h };
        y += h;
      });
      free = { x: free.x + width, y: free.y, w: free.w - width, h: free.h };
    } else {
      // A row along the top of full width.
      const height = last ? free.h : sum / free.w;
      let x = free.x;
      row.forEach((a, i) => {
        const w = i === row.length - 1 ? free.x + free.w - x : a / height;
        out[start + i] = { x, y: free.y, w, h: height };
        x += w;
      });
      free = { x: free.x, y: free.y + height, w: free.w, h: free.h - height };
    }
    start = end;
  }
  return out;
}

const r2 = (n: number) => Math.round(n * 100) / 100;

/** The label cut to `width` pixels with an ellipsis; '' when fewer than 4 characters would show. */
export function fitLabel(label: string, width: number): string {
  const max = Math.floor((width - 8) / CHAR_WIDTH);
  if (max < 4) return '';
  return label.length <= max ? label : `${label.slice(0, Math.max(1, max - 1)).trimEnd()}…`;
}

function inset(r: TreemapRect, by: number): TreemapRect {
  return { x: r.x + by, y: r.y + by, w: Math.max(0, r.w - 2 * by), h: Math.max(0, r.h - 2 * by) };
}

/** Lays out the nodes (top level in the given order; children inside their parent). */
export function buildTreemapLayout(nodes: readonly TreemapNodeInput[], width = TREEMAP_WIDTH, height = TREEMAP_HEIGHT): TreemapLayout {
  const drawable = nodes.filter((n) => n.value > 0);
  const notDrawn = nodes.length - drawable.length;
  if (drawable.length === 0) return { isEmpty: true, width, height, cells: [], notDrawn };
  const blocks = squarify(drawable.map((n) => n.value), { x: 0, y: 0, w: width, h: height });
  const cells: TreemapCell[] = [];
  let seriesNext = 0;

  drawable.forEach((node, i) => {
    const block = inset(blocks[i], GAP / 2);
    const series = node.isOther ? 0 : (seriesNext++ % 8) + 1;
    const kids = (node.children ?? []).filter((c) => c.value > 0);
    const hasHeader = kids.length > 0 && block.h >= HEADER + 18 && block.w >= 40;
    const frame: TreemapCell = {
      ...block, x: r2(block.x), y: r2(block.y), w: r2(block.w), h: r2(block.h), index: cells.length, key: node.key, level: 1, parentKey: null, label: node.label,
      text: kids.length > 0 && !hasHeader ? '' : fitLabel(node.label, block.w), caption: '', textX: r2(block.x + 4), textY: r2(block.y + 12), isOther: node.isOther, series, href: node.href ?? null, readout: node.readout, isFrame: kids.length > 0,
    };
    if (kids.length === 0 && frame.text && block.h >= 32 && node.caption) frame.caption = fitLabel(node.caption, block.w);
    cells.push(frame);
    if (kids.length === 0) return;
    const inner = inset({ x: block.x, y: block.y + (hasHeader ? HEADER : 0), w: block.w, h: block.h - (hasHeader ? HEADER : 0) }, GAP / 2);
    const rects = squarify(kids.map((k) => k.value), inner);
    kids.forEach((kid, j) => {
      const c = inset(rects[j], GAP / 2);
      const text = fitLabel(kid.label, c.w);
      cells.push({
        ...c, x: r2(c.x), y: r2(c.y), w: r2(c.w), h: r2(c.h), index: cells.length, key: kid.key, level: 2, parentKey: node.key, label: kid.label, text: c.h >= 16 ? text : '',
        caption: text && c.h >= 32 && kid.caption ? fitLabel(kid.caption, c.w) : '', textX: r2(c.x + 4), textY: r2(c.y + 12), isOther: kid.isOther || node.isOther, series, href: node.href ?? null, readout: kid.readout, isFrame: false,
      });
    });
  });
  return { isEmpty: false, width, height, cells, notDrawn };
}
