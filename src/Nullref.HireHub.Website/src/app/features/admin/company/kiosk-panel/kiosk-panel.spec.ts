import { signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { NEVER, of, throwError } from 'rxjs';
import { AuthService } from '../../../../core/auth/auth.service';
import { ConfirmService } from '../../../../shared/services/confirm.service';
import { ToastService } from '../../../../shared/notifications/toast.service';
import { WallboardService } from '../../../wallboard/wallboard.service';
import { KioskPanelComponent } from './kiosk-panel';

describe('KioskPanelComponent', () => {
  const api = { kioskStatus: vi.fn(), createKioskToken: vi.fn(), revokeKioskToken: vi.fn() };
  const confirm = { confirm: vi.fn() };
  const toast = { success: vi.fn(), error: vi.fn() };
  let fixture: ComponentFixture<KioskPanelComponent>;

  function create(slug: string | null = 'acme') {
    TestBed.configureTestingModule({
      imports: [KioskPanelComponent],
      providers: [
        { provide: WallboardService, useValue: api },
        { provide: AuthService, useValue: { currentUser: signal(slug ? { tenantSlug: slug } : null) } },
        { provide: ConfirmService, useValue: confirm },
        { provide: ToastService, useValue: toast },
      ],
    });
    fixture = TestBed.createComponent(KioskPanelComponent);
    fixture.detectChanges();
    return fixture.componentInstance;
  }

  const el = () => fixture.nativeElement as HTMLElement;
  const q = (id: string) => el().querySelector(`[data-testid="${id}"]`) as HTMLElement | null;
  const press = async (id: string) => {
    q(id)!.querySelector('button')!.click();
    await fixture.whenStable();
    fixture.detectChanges();
  };

  beforeEach(() => {
    api.kioskStatus.mockReset().mockReturnValue(of({ isActive: false }));
    api.createKioskToken.mockReset().mockReturnValue(of({ token: 'tok_123-abc', createdAt: '2026-10-11T08:00:00Z' }));
    api.revokeKioskToken.mockReset().mockReturnValue(of(undefined));
    confirm.confirm.mockReset().mockResolvedValue(true);
    toast.success.mockReset();
    toast.error.mockReset();
  });

  afterEach(() => TestBed.resetTestingModule());

  it('with no link: offers Generate, no Revoke, and says the wallboard needs a sign-in', () => {
    create();
    expect(q('kiosk-status')?.textContent).toContain('There is no kiosk link');
    expect(q('kiosk-generate')?.textContent).toContain('Generate link');
    expect(q('kiosk-revoke')).toBeNull();
    expect(q('kiosk-link-box')).toBeNull();
  });

  it('generating the first link needs no confirmation and shows the link once, token in the fragment', async () => {
    create();
    await press('kiosk-generate');

    expect(confirm.confirm).not.toHaveBeenCalled();
    expect(api.createKioskToken).toHaveBeenCalledTimes(1);
    const input = q('kiosk-link') as HTMLInputElement;
    expect(input.value).toBe(`${location.origin}/wallboard/acme#k=tok_123-abc`);
    expect(input.value).not.toContain('?');
    expect(q('kiosk-status')?.textContent).toContain('A kiosk link is active');
    expect(q('kiosk-generate')?.textContent).toContain('Regenerate link');
    expect(q('kiosk-revoke')).not.toBeNull();
  });

  it('regenerating asks first, and declining changes nothing', async () => {
    api.kioskStatus.mockReturnValue(of({ isActive: true, createdAt: '2026-10-01T08:00:00Z' }));
    create();
    expect(q('kiosk-link-box')).toBeNull();

    confirm.confirm.mockResolvedValueOnce(false);
    await press('kiosk-generate');
    expect(api.createKioskToken).not.toHaveBeenCalled();

    await press('kiosk-generate');
    expect(confirm.confirm.mock.calls[1][0].destructive).toBe(true);
    expect(api.createKioskToken).toHaveBeenCalledTimes(1);
    expect(q('kiosk-link-box')).not.toBeNull();
  });

  it('revoking asks first, then clears the link and shows the no-link state', async () => {
    api.kioskStatus.mockReturnValue(of({ isActive: true, createdAt: '2026-10-01T08:00:00Z' }));
    create();

    confirm.confirm.mockResolvedValueOnce(false);
    await press('kiosk-revoke');
    expect(api.revokeKioskToken).not.toHaveBeenCalled();

    await press('kiosk-revoke');
    expect(api.revokeKioskToken).toHaveBeenCalledTimes(1);
    expect(q('kiosk-status')?.textContent).toContain('There is no kiosk link');
    expect(q('kiosk-link-box')).toBeNull();
    expect(toast.success).toHaveBeenCalled();
  });

  it('reports a failed create and keeps the old state', async () => {
    api.createKioskToken.mockReturnValue(throwError(() => ({ status: 500 })));
    create();
    await press('kiosk-generate');

    expect(toast.error).toHaveBeenCalled();
    expect(q('kiosk-link-box')).toBeNull();
    expect(q('kiosk-status')?.textContent).toContain('There is no kiosk link');
  });

  it('blocks a second press while a request is in flight', async () => {
    api.createKioskToken.mockReturnValue(NEVER);
    const c = create();
    await press('kiosk-generate');
    await c.generate();
    expect(api.createKioskToken).toHaveBeenCalledTimes(1);
  });

  it('copies the link, and reports a clipboard failure', async () => {
    const c = create();
    await press('kiosk-generate');
    const writeText = vi.fn().mockResolvedValue(undefined);
    Object.defineProperty(navigator, 'clipboard', { value: { writeText }, configurable: true, writable: true });
    await c.copy();
    expect(writeText).toHaveBeenCalledWith(`${location.origin}/wallboard/acme#k=tok_123-abc`);
    expect(toast.success).toHaveBeenCalled();

    Object.defineProperty(navigator, 'clipboard', { value: { writeText: vi.fn().mockRejectedValue(new Error('denied')) }, configurable: true, writable: true });
    await c.copy();
    expect(toast.error).toHaveBeenCalled();
  });

  it('says so when the status cannot be loaded, and when there is no tenant address', () => {
    api.kioskStatus.mockReturnValue(throwError(() => ({ status: 500 })));
    create();
    expect(q('kiosk-load-error')).not.toBeNull();
    TestBed.resetTestingModule();
    create(null);
    expect(q('kiosk-no-slug')).not.toBeNull();
  });
});
