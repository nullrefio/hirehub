import { TestBed } from '@angular/core/testing';
import { ThemeToggleComponent } from './theme-toggle';

describe('ThemeToggleComponent', () => {
  afterEach(() => {
    localStorage.removeItem('hirehub-theme');
    document.documentElement.removeAttribute('data-theme');
  });

  it('switches the theme on click and labels the next action', () => {
    localStorage.setItem('hirehub-theme', 'light');
    const fixture = TestBed.createComponent(ThemeToggleComponent);
    fixture.detectChanges();
    const button: HTMLButtonElement = fixture.nativeElement.querySelector('button');
    expect(button.getAttribute('aria-label')).toBe('Switch to dark theme');

    button.click();
    fixture.detectChanges();

    expect(document.documentElement.getAttribute('data-theme')).toBe('dark');
    expect(button.getAttribute('aria-label')).toBe('Switch to light theme');
  });
});
