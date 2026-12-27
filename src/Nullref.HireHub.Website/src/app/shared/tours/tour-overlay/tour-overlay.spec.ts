import { TestBed } from '@angular/core/testing';
import { HelpPreferencesService } from '../help-preferences.service';
import { TourService } from '../tour.service';
import { TourOverlayComponent } from './tour-overlay';

describe('TourOverlayComponent', () => {
  function create() {
    TestBed.configureTestingModule({
      imports: [TourOverlayComponent],
      providers: [{ provide: HelpPreferencesService, useValue: { hasSeenTour: () => false, markTourSeen: vi.fn() } }],
    });
    const fixture = TestBed.createComponent(TourOverlayComponent);
    fixture.detectChanges();
    return { fixture, el: fixture.nativeElement as HTMLElement, tours: TestBed.inject(TourService) };
  }

  it('renders nothing until a tour is active, then an accessible card', async () => {
    const { fixture, el, tours } = create();
    expect(el.querySelector('.tour')).toBeNull();
    tours.start({ id: 't', title: 'T', steps: [{ target: '[data-tour="missing"]', title: 'Hello', body: '<strong>Hi</strong>' }, { title: 'Two', body: 'b' }] });
    fixture.detectChanges();
    await fixture.whenStable();
    const card = el.querySelector('[role="dialog"]')!;
    expect(card.getAttribute('aria-labelledby')).toBe('tour-card-title');
    expect(el.querySelector('#tour-card-title')?.textContent).toContain('Hello');
    expect(el.querySelector('.tour__body strong')?.textContent).toBe('Hi');
    expect(el.textContent).toContain('Step 1 of 2');
    // Missing target: centered, no spotlight.
    expect(card.classList).toContain('tour__card--center');
    expect(el.querySelector('.tour__spot')).toBeNull();
  });

  it('supports arrow keys, Done and Escape', () => {
    const { fixture, el, tours } = create();
    tours.start({ id: 't', title: 'T', steps: [{ title: 'One', body: '' }, { title: 'Two', body: '' }] });
    fixture.detectChanges();
    document.dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowRight' }));
    fixture.detectChanges();
    expect(el.textContent).toContain('Step 2 of 2');
    expect(el.querySelector('.tour__btn--primary')?.textContent).toContain('Done');
    document.dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowLeft' }));
    expect(tours.activeStepIndex()).toBe(0);
    document.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape' }));
    fixture.detectChanges();
    expect(tours.activeTour()).toBeNull();
    expect(el.querySelector('.tour')).toBeNull();
  });
});
