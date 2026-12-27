import { TestBed } from '@angular/core/testing';
import { ScopeBannerComponent } from './scope-banner';

describe('ScopeBannerComponent', () => {
  it('says what the page is narrowed to and lets the user drop it', () => {
    const fixture = TestBed.createComponent(ScopeBannerComponent);
    fixture.componentRef.setInput('label', 'Mercy Health');
    const cleared = vi.fn();
    fixture.componentInstance.cleared.subscribe(cleared);
    fixture.detectChanges();

    const banner = (fixture.nativeElement as HTMLElement).querySelector('[data-testid="scope-banner"]')!;
    expect(banner.getAttribute('role')).toBe('status');
    expect(banner.textContent).toContain('Showing only Mercy Health.');
    ((fixture.nativeElement as HTMLElement).querySelector('[data-testid="scope-banner-clear"]') as HTMLButtonElement).click();
    expect(cleared).toHaveBeenCalledTimes(1);
  });
});
