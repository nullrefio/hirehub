import { ComponentFixture, TestBed } from '@angular/core/testing';
import { SkeletonListComponent } from './skeleton-list';
import { SkeletonTableComponent } from './skeleton-table';
import { SkeletonComponent } from './skeleton';
import { PageSkeletonComponent } from './page-skeleton';

describe('skeleton components', () => {
  it('app-skeleton is decorative and applies size + variant', () => {
    const fixture = TestBed.createComponent(SkeletonComponent);
    fixture.componentRef.setInput('variant', 'circle');
    fixture.componentRef.setInput('width', '3rem');
    fixture.detectChanges();
    const el: HTMLElement = fixture.nativeElement;
    expect(el.getAttribute('aria-hidden')).toBe('true');
    expect(el.classList.contains('skeleton--circle')).toBe(true);
    expect(el.style.width).toBe('3rem');
  });

  describe('app-skeleton-list', () => {
    let fixture: ComponentFixture<SkeletonListComponent>;
    beforeEach(() => {
      fixture = TestBed.createComponent(SkeletonListComponent);
    });

    it('renders the requested rows and lines inside a busy status region', () => {
      fixture.componentRef.setInput('rows', 3);
      fixture.componentRef.setInput('lines', 3);
      fixture.componentRef.setInput('label', 'Loading jobs');
      fixture.detectChanges();
      const el: HTMLElement = fixture.nativeElement;
      expect(el.getAttribute('role')).toBe('status');
      expect(el.getAttribute('aria-busy')).toBe('true');
      expect(el.getAttribute('aria-label')).toBe('Loading jobs');
      expect(el.querySelectorAll('app-card').length).toBe(3);
      expect(el.querySelectorAll('app-skeleton').length).toBe(9);
    });

    it('renders bare rows when cards is false', () => {
      fixture.componentRef.setInput('cards', false);
      fixture.detectChanges();
      expect(fixture.nativeElement.querySelectorAll('app-card').length).toBe(0);
    });
  });

  it('app-skeleton-table renders a header plus rows x columns cells', () => {
    const fixture = TestBed.createComponent(SkeletonTableComponent);
    fixture.componentRef.setInput('rows', 2);
    fixture.componentRef.setInput('columns', 3);
    fixture.detectChanges();
    const el: HTMLElement = fixture.nativeElement;
    expect(el.getAttribute('aria-busy')).toBe('true');
    expect(el.querySelectorAll('app-skeleton').length).toBe(9);
  });

  it('app-page-skeleton renders a busy region with a title bar and table', () => {
    const fixture = TestBed.createComponent(PageSkeletonComponent);
    fixture.detectChanges();
    const el: HTMLElement = fixture.nativeElement;
    expect(el.querySelector('[aria-busy="true"]')).toBeTruthy();
    expect(el.querySelector('app-skeleton-table')).toBeTruthy();
  });
});
