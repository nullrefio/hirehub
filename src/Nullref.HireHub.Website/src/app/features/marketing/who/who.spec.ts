import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { signal } from '@angular/core';
import { AuthService } from '../../../core/auth/auth.service';
import { WhoComponent } from './who';

describe('WhoComponent', () => {
  function render() {
    TestBed.configureTestingModule({
      imports: [WhoComponent],
      providers: [provideRouter([]), { provide: AuthService, useValue: { isAuthenticated: signal(false) } }],
    });
    const fixture = TestBed.createComponent(WhoComponent);
    fixture.detectChanges();
    return { fixture, el: fixture.nativeElement as HTMLElement };
  }

  it('selects the first segment tab by default', () => {
    const tabs = render().el.querySelectorAll('[role="tab"]');
    expect(tabs).toHaveLength(4);
    expect(tabs[0].getAttribute('aria-selected')).toBe('true');
    expect(tabs[1].getAttribute('aria-selected')).toBe('false');
  });

  it('links only the healthcare segment to /healthcare', () => {
    const { fixture, el } = render();
    expect(el.querySelectorAll('a[href="/healthcare"]')).toHaveLength(0);
    (el.querySelectorAll('[role="tab"]')[1] as HTMLElement).click();
    fixture.detectChanges();
    const links = el.querySelectorAll('a[href="/healthcare"]');
    expect(links).toHaveLength(1);
    expect(links[0].closest('.segment')?.textContent).toContain('Healthcare and clinics');
  });

  it('moves the selection with the arrow keys', () => {
    const { fixture, el } = render();
    const first = el.querySelector('[role="tab"]') as HTMLElement;
    first.dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowDown', bubbles: true }));
    fixture.detectChanges();
    expect(el.querySelectorAll('[role="tab"]')[1].getAttribute('aria-selected')).toBe('true');
  });

  it('points the demo strip at /demo', () => {
    expect(render().el.querySelector('a[href="/demo"]')?.textContent).toContain('Open the live demo');
  });
});
