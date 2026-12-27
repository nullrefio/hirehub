import { QrCodeService } from './qr-code.service';

describe('QrCodeService', () => {
  const svc = new QrCodeService();

  it('produces a square symbol with a path of dark modules', () => {
    const s = svc.symbol('https://example.com/careers/acme/jobs/1?src=flyer');
    expect(s.size).toBeGreaterThanOrEqual(21);
    expect(s.path.startsWith('M')).toBe(true);
    // every dark module is one unit square drawn at integer coordinates inside the symbol
    const cells = [...s.path.matchAll(/M(\d+) (\d+)h1v1h-1z/g)];
    expect(cells.length).toBeGreaterThan(50);
    expect(cells.every((m) => +m[1] < s.size && +m[2] < s.size)).toBe(true);
  });

  it('is deterministic and different for different text', () => {
    const a = svc.symbol('https://x.io/a');
    expect(svc.symbol('https://x.io/a')).toEqual(a);
    expect(svc.symbol('https://x.io/b').path).not.toBe(a.path);
  });

  it('draws the three finder patterns and their separators', () => {
    const s = svc.symbol('hello');
    const dark = new Set([...s.path.matchAll(/M(\d+) (\d+)h1v1h-1z/g)].map((m) => `${m[1]},${m[2]}`));
    const last = s.size - 1;
    for (const [x, y] of [[0, 0], [last, 0], [0, last], [6, 0], [0, 6]]) {
      expect(dark.has(`${x},${y}`)).toBe(true);
    }
    // the quiet gap that separates a finder pattern from the data is light
    expect(dark.has('7,0')).toBe(false);
    expect(dark.has('0,7')).toBe(false);
  });
});
