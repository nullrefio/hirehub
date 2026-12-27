import { TestBed } from '@angular/core/testing';
import { signal } from '@angular/core';
import { AuthService } from '../../../../core/auth/auth.service';
import { ToastService } from '../../../../shared/notifications/toast.service';
import { EmbedJobsPanelComponent } from './embed-jobs-panel';

describe('EmbedJobsPanelComponent', () => {
  const toast = { success: vi.fn(), error: vi.fn() };

  function create(slug: string | null = 'brightwater-analytics') {
    TestBed.configureTestingModule({
      imports: [EmbedJobsPanelComponent],
      providers: [
        { provide: AuthService, useValue: { currentUser: signal(slug ? { tenantSlug: slug } : null) } },
        { provide: ToastService, useValue: toast },
      ],
    });
    const fixture = TestBed.createComponent(EmbedJobsPanelComponent);
    fixture.detectChanges();
    return fixture;
  }

  beforeEach(() => {
    toast.success.mockReset();
    toast.error.mockReset();
  });

  it('builds the snippet and preview from the slug and options', () => {
    const f = create();
    const el = f.nativeElement as HTMLElement;
    const snippet = el.querySelector('[data-testid="embed-snippet"]')!.textContent!;
    expect(snippet).toContain('data-hirehub-jobs="brightwater-analytics"');
    expect(snippet).toContain('data-limit="5"');
    expect(snippet).toContain(`${location.origin}/embed/hirehub-jobs.js`);
    f.componentInstance.setLimit('7');
    f.componentInstance.setTheme('dark');
    f.detectChanges();
    expect(el.querySelector('[data-testid="embed-snippet"]')!.textContent).toContain('data-limit="7" data-theme="dark"');
    expect(el.querySelector('iframe')!.getAttribute('src')).toBe(
      `${location.origin}/careers/brightwater-analytics/embed?limit=7&theme=dark`,
    );
  });

  it('clamps the limit and ignores an unknown theme', () => {
    const f = create();
    f.componentInstance.setLimit('500');
    f.componentInstance.setTheme('x');
    expect(f.componentInstance.limit()).toBe(50);
    expect(f.componentInstance.theme()).toBe('auto');
  });

  it('copies the snippet, and reports a clipboard failure', async () => {
    const f = create();
    const writeText = vi.fn().mockResolvedValue(undefined);
    // writable: ticket-detail.spec.ts later replaces navigator.clipboard with Object.assign, which throws on a read-only property
    // when both files share one environment.
    Object.defineProperty(navigator, 'clipboard', { value: { writeText }, configurable: true, writable: true });
    await f.componentInstance.copy();
    expect(writeText).toHaveBeenCalledWith(f.componentInstance.snippet());
    expect(toast.success).toHaveBeenCalled();
    writeText.mockRejectedValue(new Error('no'));
    await f.componentInstance.copy();
    expect(toast.error).toHaveBeenCalled();
  });

  it('resizes the preview only for height messages from its own iframe', () => {
    const f = create();
    const frame = (f.nativeElement as HTMLElement).querySelector('iframe')!;
    const msg = (source: unknown, origin: string, data: unknown) =>
      f.componentInstance.onMessage({ source, origin, data } as MessageEvent);
    msg(window, location.origin, { type: 'hirehub:height', height: 999 });
    msg(frame.contentWindow, 'https://evil.example', { type: 'hirehub:height', height: 999 });
    msg(frame.contentWindow, location.origin, { type: 'hirehub:height', height: '999' });
    expect(f.componentInstance.previewHeight()).toBe(200);
    msg(frame.contentWindow, location.origin, { type: 'hirehub:height', height: 345.2 });
    expect(f.componentInstance.previewHeight()).toBe(346);
  });

  it('explains when there is no career site address', () => {
    const el = create(null).nativeElement as HTMLElement;
    expect(el.querySelector('iframe')).toBeNull();
    expect(el.textContent).toContain('not available');
  });
});
