import { Component } from '@angular/core';
import { Router, provideRouter } from '@angular/router';
import { TestBed } from '@angular/core/testing';
import { App } from './app';

@Component({ standalone: true, template: '' })
class Dummy {}

describe('App', () => {
  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [App],
      providers: [provideRouter([])],
    }).compileComponents();
  });

  it('should create the app', () => {
    const fixture = TestBed.createComponent(App);
    const app = fixture.componentInstance;
    expect(app).toBeTruthy();
  });

  it('applies the stored theme on the root so public pages honour dark mode', () => {
    localStorage.setItem('hirehub-theme', 'dark');
    try {
      TestBed.createComponent(App);
      expect(document.documentElement.getAttribute('data-theme')).toBe('dark');
    } finally {
      localStorage.removeItem('hirehub-theme');
      document.documentElement.removeAttribute('data-theme');
    }
  });

  it('shows the floating theme toggle only on candidate pages', async () => {
    const router = TestBed.inject(Router);
    router.resetConfig([
      { path: 'careers/:slug', component: Dummy },
      { path: 'board', component: Dummy },
    ]);
    const fixture = TestBed.createComponent(App);
    await router.navigateByUrl('/careers/acme');
    fixture.detectChanges();
    expect(fixture.nativeElement.querySelector('app-theme-toggle')).not.toBeNull();

    await router.navigateByUrl('/board');
    fixture.detectChanges();
    expect(fixture.nativeElement.querySelector('app-theme-toggle')).toBeNull();
  });
});
