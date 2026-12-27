import { HireHubTitleStrategy } from './hirehub-title-strategy';

describe('HireHubTitleStrategy.format', () => {
  it('prefixes a page title with HireHub:', () => {
    expect(HireHubTitleStrategy.format('Board')).toBe('HireHub: Board');
  });

  it('turns "X | HireHub" into "HireHub: X"', () => {
    expect(HireHubTitleStrategy.format('Product | HireHub')).toBe('HireHub: Product');
  });

  it('falls back to plain HireHub when the route has no title', () => {
    expect(HireHubTitleStrategy.format(undefined)).toBe('HireHub');
  });

  it('leaves titles that already start with HireHub alone', () => {
    expect(HireHubTitleStrategy.format('HireHub | Applicant tracking for small teams')).toBe(
      'HireHub | Applicant tracking for small teams',
    );
  });
});
