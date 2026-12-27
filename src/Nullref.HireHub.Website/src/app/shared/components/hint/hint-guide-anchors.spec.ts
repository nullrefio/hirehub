import { readdirSync, readFileSync, statSync } from 'node:fs';
import { join } from 'node:path';

/**
 * Chunk 56: every "Read more in the guide" link must land on a real section of the walk-through,
 * and the walk-through's own links must resolve. Reads the sources and the guide as text, so it
 * needs no TestBed.
 */
const ROOT = join(process.cwd(), 'src/app');
const GUIDE = readFileSync(join(process.cwd(), 'public/help/hirehub-walkthrough.html'), 'utf8');
const GUIDE_IDS = new Set([...GUIDE.matchAll(/\sid="([^"]+)"/g)].map((m) => m[1]));

function sources(dir: string): string[] {
  return readdirSync(dir).flatMap((name) => {
    const path = join(dir, name);
    if (statSync(path).isDirectory()) return sources(path);
    return name.endsWith('.html') || (name.endsWith('.ts') && !name.endsWith('.spec.ts')) ? [path] : [];
  });
}

/** Every walk-through anchor the app links to: `guide="x"` on hints, `guide: 'x'` in page help, and literal URLs. */
function usedAnchors(): Map<string, string[]> {
  const used = new Map<string, string[]>();
  const add = (anchor: string, file: string) => used.set(anchor, [...(used.get(anchor) ?? []), file.replace(ROOT, '')]);
  for (const file of sources(ROOT)) {
    const text = readFileSync(file, 'utf8');
    for (const m of text.matchAll(/<app-hint\b[^>]*?\sguide="([a-z0-9-]+)"/g)) add(m[1], file);
    for (const m of text.matchAll(/\bguide:\s*'([a-z0-9-]+)'/g)) add(m[1], file);
    for (const m of text.matchAll(/hirehub-walkthrough\.html#([a-z0-9-]+)/g)) add(m[1], file);
  }
  return used;
}

describe('walk-through anchors', () => {
  it('has a section for every guide link in the app', () => {
    const used = usedAnchors();
    expect(used.size).toBeGreaterThan(10);
    const missing = [...used].filter(([anchor]) => !GUIDE_IDS.has(anchor)).map(([anchor, files]) => `${anchor} (${files.join(', ')})`);
    expect(missing).toEqual([]);
  });

  it('links Part C pages to their own section', () => {
    const used = usedAnchors();
    for (const anchor of [
      'ins-desk', 'ins-readiness', 'ins-radar', 'ins-licence', 'ins-assignments', 'ins-timeline', 'ins-ending', 'ins-team', 'ins-yield', 'ins-demand',
      'ins-targets', 'ins-clients', 'ins-grid', 'ins-compare', 'ins-queues', 'ins-submittals', 'ins-calendar', 'ins-hotlists',
      'ins-openings', 'ins-spread', 'ins-crosstab', 'ins-ttf', 'ins-digest',
    ]) {
      expect(GUIDE_IDS.has(anchor), `${anchor} is in the guide`).toBe(true);
      expect(used.has(anchor), `${anchor} is linked from the app`).toBe(true);
    }
  });

  it('has working in-page links and no duplicate ids', () => {
    const ids = [...GUIDE.matchAll(/\sid="([^"]+)"/g)].map((m) => m[1]);
    expect(ids.filter((id, i) => ids.indexOf(id) !== i)).toEqual([]);
    const broken = [...GUIDE.matchAll(/href="#([^"]+)"/g)].map((m) => m[1]).filter((id) => !GUIDE_IDS.has(id));
    expect(broken).toEqual([]);
  });

  it('keeps a placeholder, not a fake picture, for every screenshot still to add', () => {
    const placeholders = [...GUIDE.matchAll(/class="shot-todo"\s+id="(shot-s\d+)"/g)].map((m) => m[1]);
    expect(placeholders).toHaveLength(27);
    for (const id of placeholders) {
      expect(GUIDE).toContain(`Screenshot to be added from the Cedar Grove demo tenant, light theme, 1280 px.`);
      expect(GUIDE).toContain(`id="ins-shots"`);
      expect(new RegExp(`id="${id}"[\\s\\S]*?role="img" aria-label="Screenshot to be added`).test(GUIDE), id).toBe(true);
    }
  });
});
