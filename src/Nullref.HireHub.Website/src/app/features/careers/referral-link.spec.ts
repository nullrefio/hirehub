import { TestBed } from '@angular/core/testing';
import { of, throwError } from 'rxjs';
import { PublicReferralService } from '../../api/services/public-referral.service';
import { ReferralLinkService } from './referral-link';

describe('ReferralLinkService', () => {
  const opened = vi.fn<(p: { tenantSlug: string; code: string }) => unknown>();

  function create(): ReferralLinkService {
    TestBed.configureTestingModule({
      providers: [{ provide: PublicReferralService, useValue: { apiV1PublicTenantSlugReferralsCodeOpenedPost: opened } }],
    });
    return TestBed.inject(ReferralLinkService);
  }

  beforeEach(() => {
    sessionStorage.clear();
    opened.mockReset().mockReturnValue(of(undefined));
  });

  it('takes a code from the page address, remembers it for the tenant and reports it opened once', () => {
    const service = create();

    expect(service.resolve('acme', 'ABCDEFGHJKLM')).toBe('ABCDEFGHJKLM');
    expect(opened).toHaveBeenCalledTimes(1);
    expect(opened).toHaveBeenCalledWith({ tenantSlug: 'acme', code: 'ABCDEFGHJKLM' });

    // Later pages of the visit carry nothing in the address: the remembered code comes back, and nothing is reported again.
    expect(service.resolve('acme', null)).toBe('ABCDEFGHJKLM');
    expect(service.resolve('acme', 'ABCDEFGHJKLM')).toBe('ABCDEFGHJKLM');
    expect(opened).toHaveBeenCalledTimes(1);
  });

  it('keeps codes apart per tenant', () => {
    const service = create();
    service.resolve('acme', 'ABCDEFGHJKLM');

    expect(service.resolve('other', null)).toBeNull();
  });

  it('ignores anything that cannot be a code', () => {
    const service = create();

    for (const bad of [null, undefined, '', '   ', 'short', '<script>alert(1)</script>', 'has space in', 'A'.repeat(41)]) {
      expect(service.resolve('acme', bad)).toBeNull();
    }
    expect(opened).not.toHaveBeenCalled();
  });

  it('a newer code replaces the remembered one and is reported too', () => {
    const service = create();
    service.resolve('acme', 'ABCDEFGHJKLM');

    expect(service.resolve('acme', 'NNNNNNNNNNNN')).toBe('NNNNNNNNNNNN');
    expect(opened).toHaveBeenCalledTimes(2);
  });

  it('never lets a failed report reach the visitor', () => {
    opened.mockReturnValue(throwError(() => ({ status: 500 })));
    const service = create();

    expect(() => service.resolve('acme', 'ABCDEFGHJKLM')).not.toThrow();
    expect(service.resolve('acme', null)).toBe('ABCDEFGHJKLM');
  });

  it('still returns the code when the browser blocks storage', () => {
    const service = create();
    const spy = vi.spyOn(Storage.prototype, 'setItem').mockImplementation(() => {
      throw new Error('blocked');
    });
    try {
      expect(service.resolve('acme', 'ABCDEFGHJKLM')).toBe('ABCDEFGHJKLM');
    } finally {
      spy.mockRestore();
    }
  });
});
