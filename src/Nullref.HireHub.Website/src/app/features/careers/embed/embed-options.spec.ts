import { parseEmbedColor, parseEmbedLimit, parseEmbedTheme } from './embed-options';

describe('embed options', () => {
  it('limits: default 10, clamps to 1..50, ignores junk', () => {
    expect(parseEmbedLimit(null)).toBe(10);
    expect(parseEmbedLimit('5')).toBe(5);
    expect(parseEmbedLimit('0')).toBe(10);
    expect(parseEmbedLimit('999')).toBe(50);
    expect(parseEmbedLimit('-3')).toBe(10);
    expect(parseEmbedLimit('3abc')).toBe(10);
    expect(parseEmbedLimit('1e2')).toBe(10);
  });

  it('theme: only light or dark, else auto', () => {
    expect(parseEmbedTheme('dark')).toBe('dark');
    expect(parseEmbedTheme('light')).toBe('light');
    expect(parseEmbedTheme('neon')).toBe('auto');
    expect(parseEmbedTheme(null)).toBe('auto');
  });

  it('accent: strict hex only, normalised', () => {
    expect(parseEmbedColor('1E3A8A')).toBe('#1e3a8a');
    expect(parseEmbedColor('#abc')).toBe('#aabbcc');
    expect(parseEmbedColor('red')).toBeNull();
    expect(parseEmbedColor('#12345')).toBeNull();
    expect(parseEmbedColor('red;background:url(//evil)')).toBeNull();
    expect(parseEmbedColor('#fff;x')).toBeNull();
    expect(parseEmbedColor(null)).toBeNull();
  });
});
