import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { HelpPreferencesService } from './help-preferences.service';
import { PageTour } from './tour.model';
import { TOUR_AUTOSTART_DELAY_MS, TOUR_AUTOSTART_SETTLE_MS, TourService, usePageTour } from './tour.service';

const TOUR: PageTour = {
  id: 'demo',
  title: 'Demo',
  steps: [
    { target: '[data-tour="a"]', title: 'A', body: 'a' },
    { title: 'B', body: 'b' },
    { title: 'C', body: 'c' },
  ],
};

describe('TourService', () => {
  let seen: Set<string>;
  let prefs: { hasSeenTour: (id: string) => boolean; markTourSeen: ReturnType<typeof vi.fn> };

  function create() {
    seen = new Set();
    prefs = { hasSeenTour: (id) => seen.has(id), markTourSeen: vi.fn((id: string) => seen.add(id)) };
    TestBed.configureTestingModule({ providers: [{ provide: HelpPreferencesService, useValue: prefs }] });
    return TestBed.inject(TourService);
  }

  afterEach(() => {
    vi.useRealTimers();
    document.body.querySelectorAll('.modal__backdrop').forEach((e) => e.remove());
  });

  it('register sets the current tour and unregister clears it only while still current', () => {
    const tours = create();
    const off1 = tours.register(TOUR);
    expect(tours.currentTour()).toBe(TOUR);
    const other = { ...TOUR, id: 'other' };
    const off2 = tours.register(other);
    off1();
    expect(tours.currentTour()).toBe(other);
    off2();
    expect(tours.currentTour()).toBeNull();
  });

  it('start/next/back/end walk the steps and mark the tour seen', () => {
    const tours = create();
    expect(tours.start()).toBe(false);
    tours.register(TOUR);
    expect(tours.start()).toBe(true);
    expect(tours.activeTour()).toBe(TOUR);
    expect(tours.activeStep()?.title).toBe('A');
    tours.back();
    expect(tours.activeStepIndex()).toBe(0);
    tours.next();
    tours.next();
    expect(tours.activeStep()?.title).toBe('C');
    tours.back();
    expect(tours.activeStepIndex()).toBe(1);
    tours.next();
    tours.next(); // past the last step ends it
    expect(tours.activeTour()).toBeNull();
    expect(prefs.markTourSeen).toHaveBeenCalledWith('demo');
  });

  it('end() closes and marks seen; unregistering the active tour ends it', () => {
    const tours = create();
    const off = tours.register(TOUR);
    tours.start();
    tours.end();
    expect(tours.activeTour()).toBeNull();
    expect(seen.has('demo')).toBe(true);
    tours.start();
    off();
    expect(tours.activeTour()).toBeNull();
  });

  it('auto-starts an unseen autoStart tour once, after the delay', () => {
    vi.useFakeTimers();
    const tours = create();
    const auto = { ...TOUR, autoStart: true };
    tours.register(auto);
    expect(tours.activeTour()).toBeNull();
    vi.advanceTimersByTime(TOUR_AUTOSTART_DELAY_MS + TOUR_AUTOSTART_SETTLE_MS);
    expect(tours.activeTour()).toBe(auto);
    tours.end();
    tours.register(auto);
    vi.advanceTimersByTime(TOUR_AUTOSTART_DELAY_MS + TOUR_AUTOSTART_SETTLE_MS);
    expect(tours.activeTour()).toBeNull();
  });

  it('does not auto-start when a dialog is open or the page left first', () => {
    vi.useFakeTimers();
    const tours = create();
    const auto = { ...TOUR, autoStart: true };
    const backdrop = document.createElement('div');
    backdrop.className = 'modal__backdrop';
    document.body.appendChild(backdrop);
    tours.register(auto);
    vi.advanceTimersByTime(TOUR_AUTOSTART_DELAY_MS + TOUR_AUTOSTART_SETTLE_MS);
    expect(tours.activeTour()).toBeNull();
    backdrop.remove();

    const off = tours.register(auto);
    off();
    vi.advanceTimersByTime(TOUR_AUTOSTART_DELAY_MS + TOUR_AUTOSTART_SETTLE_MS);
    expect(tours.activeTour()).toBeNull();
    expect(seen.has('demo')).toBe(false);
  });

  it('usePageTour registers for the component lifetime', () => {
    @Component({ standalone: true, template: '' })
    class PageComponent {
      constructor() {
        usePageTour(TOUR);
      }
    }
    const tours = create();
    const fixture = TestBed.createComponent(PageComponent);
    expect(tours.currentTour()).toBe(TOUR);
    fixture.destroy();
    expect(tours.currentTour()).toBeNull();
  });
});
