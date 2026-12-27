import { readdirSync, readFileSync, statSync } from 'node:fs';
import { join } from 'node:path';
import { PAGE_HELP } from './page-help-registry';

function sources(dir: string): string[] {
  return readdirSync(dir).flatMap((name) => {
    const path = join(dir, name);
    if (statSync(path).isDirectory()) return sources(path);
    return name.endsWith('.html') || (name.endsWith('.ts') && !name.endsWith('.spec.ts')) ? [path] : [];
  });
}

const ROOT = join(process.cwd(), 'src/app');

describe('PAGE_HELP registry', () => {
  it('has complete, plain-text entries', () => {
    const problems: string[] = [];
    for (const [key, help] of Object.entries(PAGE_HELP)) {
      if (!help.title) problems.push(`${key}: no title`);
      if (help.what.length < 20) problems.push(`${key}: "what" is too short`);
      if (help.does.length === 0) problems.push(`${key}: nothing in "does"`);
      const text = JSON.stringify(help);
      if (/<[a-z/]/i.test(text)) problems.push(`${key}: contains markup`);
      if (text.includes('\u2014')) problems.push(`${key}: contains an em dash`);
    }
    expect(problems).toEqual([]);
  });

  it('has an entry for every key used by <app-page-help> in the app', () => {
    const used = new Set<string>();
    for (const file of sources(ROOT)) {
      for (const m of readFileSync(file, 'utf8').matchAll(/<app-page-help[^>]*?\skey="([a-z][a-z0-9-]*)"/g)) used.add(m[1]);
    }
    expect(used.size).toBeGreaterThan(10);
    expect([...used].filter((key) => !PAGE_HELP[key])).toEqual([]);
  });
});
