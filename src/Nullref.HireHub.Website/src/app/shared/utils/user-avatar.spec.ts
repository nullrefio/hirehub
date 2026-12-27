import { assignAvatarColors, AVATAR_COLORS, userAvatarColor, userInitials } from './user-avatar';

describe('user-avatar', () => {
  it('builds up to two initials', () => {
    expect(userInitials('Uma User')).toBe('UU');
    expect(userInitials('  jane  q  doe ')).toBe('JD');
    expect(userInitials('Cher')).toBe('C');
    expect(userInitials('   ')).toBe('?');
  });

  it('gives the same colour for the same id and a hex colour always', () => {
    expect(userAvatarColor('u1')).toBe(userAvatarColor('u1'));
    expect(userAvatarColor('some-guid-1234')).toMatch(/^#[0-9a-f]{6}$/);
    expect(userAvatarColor('')).toMatch(/^#[0-9a-f]{6}$/);
  });

  it('assigns every user a different colour until the palette runs out', () => {
    const ids = Array.from({ length: AVATAR_COLORS.length }, (_, i) => 'user-' + i);
    const colors = assignAvatarColors(ids);
    expect(new Set(colors.values()).size).toBe(AVATAR_COLORS.length);
    // Independent of input order, and duplicates are ignored.
    expect(assignAvatarColors([...ids].reverse().concat(ids[0]))).toEqual(colors);
    // Wraps around instead of failing when there are more users than colours.
    expect(assignAvatarColors([...ids, 'user-extra']).size).toBe(AVATAR_COLORS.length + 1);
  });
});
