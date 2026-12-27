import { TreemapNodeInput, buildTreemapLayout, fitLabel, squarify } from './treemap-model';

const node = (key: string, value: number, over: Partial<TreemapNodeInput> = {}): TreemapNodeInput => ({ key, label: key, value, isOther: false, readout: key, ...over });

describe('treemap model (Chunk 65b)', () => {
  it('squarifies into rectangles that tile the area in proportion to the values, inside the bounds', () => {
    const rect = { x: 0, y: 0, w: 600, h: 400 };
    const values = [6, 6, 4, 3, 2, 2, 1];
    const rects = squarify(values, rect);
    const total = values.reduce((a, b) => a + b, 0);
    rects.forEach((r, i) => {
      expect(r.w * r.h).toBeCloseTo((values[i] / total) * 600 * 400, 3);
      expect(r.x).toBeGreaterThanOrEqual(-1e-9);
      expect(r.y).toBeGreaterThanOrEqual(-1e-9);
      expect(r.x + r.w).toBeLessThanOrEqual(600 + 1e-9);
      expect(r.y + r.h).toBeLessThanOrEqual(400 + 1e-9);
    });
    expect(rects.reduce((a, r) => a + r.w * r.h, 0)).toBeCloseTo(600 * 400, 3);
  });

  it('keeps cells reasonably square (worst aspect ratio under 4 for a spread of values)', () => {
    const rects = squarify([6, 6, 4, 3, 2, 2, 1], { x: 0, y: 0, w: 600, h: 400 });
    rects.forEach((r) => expect(Math.max(r.w / r.h, r.h / r.w)).toBeLessThan(4));
  });

  it('is deterministic and handles a single value and no values', () => {
    const a = squarify([3, 2, 1], { x: 0, y: 0, w: 100, h: 50 });
    expect(squarify([3, 2, 1], { x: 0, y: 0, w: 100, h: 50 })).toEqual(a);
    expect(squarify([5], { x: 0, y: 0, w: 100, h: 50 })).toEqual([{ x: 0, y: 0, w: 100, h: 50 }]);
    expect(squarify([], { x: 0, y: 0, w: 100, h: 50 })).toEqual([]);
  });

  it('cuts a label to the room it has and drops it when fewer than four characters fit', () => {
    expect(fitLabel('Cedar Grove Health', 200)).toBe('Cedar Grove Health');
    expect(fitLabel('Cedar Grove Health', 70)).toMatch(/…$/);
    expect(fitLabel('Cedar Grove Health', 20)).toBe('');
  });

  it('lays out client frames then their facilities in reading order, facilities inside their client', () => {
    const layout = buildTreemapLayout([
      node('c1', 60, { href: '/clients/c1', children: [node('f1', 40), node('f2', 20)] }),
      node('c2', 40, { isOther: true, label: 'Other clients' }),
    ]);
    expect(layout.cells.map((c) => `${c.level}:${c.key}`)).toEqual(['1:c1', '2:f1', '2:f2', '1:c2']);
    expect(layout.cells.map((c) => c.index)).toEqual([0, 1, 2, 3]);
    const [c1, f1, f2, c2] = layout.cells;
    expect(c1.isFrame).toBe(true);
    for (const f of [f1, f2]) {
      expect(f.x).toBeGreaterThanOrEqual(c1.x);
      expect(f.y).toBeGreaterThanOrEqual(c1.y);
      expect(f.x + f.w).toBeLessThanOrEqual(c1.x + c1.w + 1e-6);
      expect(f.y + f.h).toBeLessThanOrEqual(c1.y + c1.h + 1e-6);
      expect(f.href).toBe('/clients/c1');
    }
    expect(c2.isOther).toBe(true);
    expect(c2.href).toBeNull();
    expect(c2.series).toBe(0);
    expect(c1.series).toBe(1);
  });

  it('leaves out nodes with no positive value and counts them', () => {
    const layout = buildTreemapLayout([node('a', 10), node('b', 0), node('c', -4)]);
    expect(layout.cells.map((c) => c.key)).toEqual(['a']);
    expect(layout.notDrawn).toBe(2);
    expect(buildTreemapLayout([node('z', 0)]).isEmpty).toBe(true);
  });

  it('labels a roomy cell with a name and a caption, and a tiny cell with neither', () => {
    const layout = buildTreemapLayout([node('Big client', 99, { caption: '$99 · 99%' }), node('x', 1)]);
    expect(layout.cells[0].text).toBe('Big client');
    expect(layout.cells[0].caption).toBe('$99 · 99%');
    expect(layout.cells[1].text).toBe('');
  });
});
