import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { HelpPreferencesService } from '../../tours/help-preferences.service';
import { HintComponent } from './hint';

@Component({
  standalone: true,
  imports: [HintComponent],
  template: `
    <div role="button" tabindex="0" (click)="outerClicks = outerClicks + 1" (keydown.enter)="outerClicks = outerClicks + 1">
      <app-hint title="Stages">Stage <strong>help</strong></app-hint>
      <app-hint title="Posting" guide="b1">Posting help</app-hint>
    </div>
    <p id="outside">outside</p>
  `,
})
class HostComponent {
  outerClicks = 0;
}

describe('HintComponent', () => {
  const enabled = signal(true);

  function create() {
    TestBed.configureTestingModule({
      imports: [HostComponent],
      providers: [{ provide: HelpPreferencesService, useValue: { hintsEnabled: enabled } }],
    });
    const fixture = TestBed.createComponent(HostComponent);
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    const buttons = () => Array.from(el.querySelectorAll<HTMLButtonElement>('.hint__btn'));
    const pops = () => Array.from(document.querySelectorAll<HTMLElement>('.hint__pop'));
    return { fixture, el, buttons, pops };
  }

  beforeEach(() => enabled.set(true));

  it('renders an accessible ? button that toggles its popover without bubbling', () => {
    const { fixture, buttons, pops } = create();
    const [btn] = buttons();
    expect(btn.type).toBe('button');
    expect(btn.getAttribute('aria-label')).toBe('Help: Stages');
    expect(btn.getAttribute('aria-expanded')).toBe('false');
    expect(fixture.nativeElement.querySelector('app-hint').hasAttribute('title')).toBe(false);
    btn.click();
    fixture.detectChanges();
    expect(btn.getAttribute('aria-expanded')).toBe('true');
    expect(pops()[0].hidden).toBe(false);
    expect(pops()[0].textContent).toContain('Stages');
    expect(pops()[0].querySelector('strong')?.textContent).toBe('help');
    expect(fixture.componentInstance.outerClicks).toBe(0);
    btn.click();
    fixture.detectChanges();
    expect(pops()[0].hidden).toBe(true);
  });

  it('keeps only one popover open and links to the guide section', () => {
    const { fixture, buttons, pops } = create();
    buttons()[0].click();
    fixture.detectChanges();
    buttons()[1].click();
    fixture.detectChanges();
    expect(pops()[0].hidden).toBe(true);
    expect(pops()[1].hidden).toBe(false);
    const link = pops()[1].querySelector('a')!;
    expect(link.getAttribute('href')).toBe('/help/hirehub-walkthrough.html#b1');
    expect(link.target).toBe('_blank');
    expect(pops()[0].querySelector('a')).toBeNull();
  });

  it('closes on outside click and on Escape (returning focus to the button)', () => {
    const { fixture, el, buttons, pops } = create();
    buttons()[0].click();
    fixture.detectChanges();
    (el.querySelector('#outside') as HTMLElement).click();
    fixture.detectChanges();
    expect(pops()[0].hidden).toBe(true);

    buttons()[0].click();
    fixture.detectChanges();
    pops()[0].dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
    fixture.detectChanges();
    expect(pops()[0].hidden).toBe(true);
    expect(document.activeElement).toBe(buttons()[0]);
  });

  it('renders nothing when hints are turned off', () => {
    enabled.set(false);
    const { buttons, pops } = create();
    expect(buttons().length).toBe(0);
    expect(pops().every((p) => p.hidden)).toBe(true);
  });

  it('removes its popover from <body> when destroyed', () => {
    const { fixture, pops } = create();
    expect(pops().length).toBe(2);
    fixture.destroy();
    expect(pops().length).toBe(0);
  });
});
