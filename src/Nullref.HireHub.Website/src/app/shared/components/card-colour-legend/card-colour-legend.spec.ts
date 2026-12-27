import { TestBed } from '@angular/core/testing';
import { STAGE_TIME_LEGEND } from '../kanban-card/card-colour';
import { CardColourLegendComponent } from './card-colour-legend';

describe('CardColourLegendComponent', () => {
  function render(title: string, items: { key: string; label: string; css: string }[]): HTMLElement {
    TestBed.configureTestingModule({ imports: [CardColourLegendComponent] });
    const fixture = TestBed.createComponent(CardColourLegendComponent);
    fixture.componentRef.setInput('title', title);
    fixture.componentRef.setInput('items', items);
    fixture.detectChanges();
    return fixture.nativeElement as HTMLElement;
  }

  it('spells out every colour in words next to a swatch', () => {
    const el = render('Time in stage', STAGE_TIME_LEGEND);
    const text = el.textContent ?? '';
    for (const word of ['Time in stage:', 'Within target', 'At target', 'Over target', 'No target']) expect(text).toContain(word);
    expect(el.querySelectorAll('[role="listitem"]').length).toBe(4);
    expect(el.querySelector('[role="list"]')?.getAttribute('aria-label')).toBe('Card colour: Time in stage');
  });

  it('paints each swatch with its own colour and hides it from assistive technology', () => {
    const el = render('Recruiter', [{ key: 'u1', label: 'Uma', css: 'rgb(1, 2, 3)' }]);
    const swatch = el.querySelector('.legend__swatch') as HTMLElement;
    expect(swatch.style.backgroundColor).toBe('rgb(1, 2, 3)');
    expect(swatch.getAttribute('aria-hidden')).toBe('true');
  });

  it('renders nothing when there is nothing to explain', () => {
    expect(render('None', []).querySelector('.legend')).toBeNull();
  });
});
