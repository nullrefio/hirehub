import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { progressView, trendView } from '../kpi-tile-model';
import { KpiTileComponent } from './kpi-tile';

describe('KpiTileComponent', () => {
  let fixture: ComponentFixture<KpiTileComponent>;
  const el = () => fixture.nativeElement as HTMLElement;
  const q = (id: string) => el().querySelector(`[data-testid="${id}"]`) as HTMLElement | null;

  function create(inputs: Record<string, unknown>) {
    TestBed.configureTestingModule({ imports: [KpiTileComponent], providers: [provideRouter([])] });
    fixture = TestBed.createComponent(KpiTileComponent);
    for (const [key, value] of Object.entries(inputs)) fixture.componentRef.setInput(key, value);
    fixture.detectChanges();
  }

  it('shows the label, the number and the caption, with one accessible name for all of it', () => {
    create({ label: 'Interviews', value: 4, caption: 'this week', trend: trendView('up', 4, 3), note: '3 interviews in all of last week' });
    expect(el().textContent).toContain('Interviews');
    expect(q('kpi-value')?.textContent).toBe('4');
    expect(el().querySelector('[role="group"]')?.getAttribute('aria-label')).toBe(
      'Interviews: 4 this week. Up 1 on last week at this point. 3 interviews in all of last week.',
    );
  });

  it('writes the trend in words next to the arrow', () => {
    create({ label: 'Offers', value: 1, trend: trendView('down', 1, 3) });
    const trend = q('kpi-trend')!;
    expect(trend.textContent).toContain('Down 2 on last week at this point');
    expect(trend.querySelector('.kpi__arrow')?.getAttribute('aria-hidden')).toBe('true');
  });

  it('omits the trend, note and sparkline when not given', () => {
    create({ label: 'Starts', value: 0 });
    expect(q('kpi-trend')).toBeNull();
    expect(q('kpi-note')).toBeNull();
    expect(q('sparkline')).toBeNull();
  });

  it('draws a sparkline named after the tile when a series is given', () => {
    create({ label: 'Offers', value: 1, series: [0, 1, 1], seriesLabels: ['a', 'b', 'c'], noun: 'offers' });
    expect(q('sparkline')).not.toBeNull();
    expect(el().querySelector('title')?.textContent).toBe('Offers: Last 12 weeks');
  });

  it('is a link with the full name when given a target', () => {
    create({ label: 'Expiring credentials', value: 3, caption: 'in the next 30 days', link: '/credential-expiries' });
    const link = q('kpi-link')!;
    expect(link.getAttribute('href')).toBe('/credential-expiries');
    expect(link.getAttribute('aria-label')).toBe('Expiring credentials: 3 in the next 30 days.');
  });

  it('shows no progress bar without a target', () => {
    create({ label: 'Submittals', value: 7 });
    expect(q('kpi-progress')).toBeNull();
  });

  it('shows "7 / 10" with a bar AND the words, and reads them in the tile name', () => {
    create({ label: 'Submittals', value: 7, caption: 'this week', progress: progressView(7, 10, true) });
    expect(q('kpi-progress-figures')?.textContent).toBe('7 / 10');
    expect(q('kpi-progress-text')?.textContent).toBe('70% of your weekly target');
    expect((q('kpi-progress-bar')!.querySelector('.kpi__bar-fill') as HTMLElement).style.width).toBe('70%');
    expect(q('kpi-progress-bar')!.classList.contains('kpi__bar--met')).toBe(false);
    expect(el().querySelector('[role="group"]')?.getAttribute('aria-label')).toBe('Submittals: 7 this week. 7 / 10, 70% of your weekly target.');
  });

  it('marks a met target in words and in the bar pattern class', () => {
    create({ label: 'Submittals', value: 12, progress: progressView(12, 10, false) });
    expect(q('kpi-progress-text')?.textContent).toBe('120% of the team weekly target, met');
    expect(q('kpi-progress-bar')!.classList.contains('kpi__bar--met')).toBe(true);
    expect((q('kpi-progress-bar')!.querySelector('.kpi__bar-fill') as HTMLElement).style.width).toBe('100%');
  });

  it('passes a weekly target to its sparkline as a dashed goal line (Chunk 62c)', () => {
    create({ label: 'Offers', value: 1, series: [0, 1, 2], seriesGoal: { value: 3, label: 'team target 3 a week' }, noun: 'offers' });
    expect(q('sparkline-goal')).not.toBeNull();
    expect(q('sparkline-goal-text')?.textContent).toContain('team target 3 a week');
  });
});
