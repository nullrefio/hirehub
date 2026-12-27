import { ComponentFixture, TestBed } from '@angular/core/testing';
import { CardMenuComponent } from './card-menu';

describe('CardMenuComponent', () => {
  let fixture: ComponentFixture<CardMenuComponent>;
  let el: HTMLElement;
  let markBlocked: ReturnType<typeof vi.fn>;
  let clearBlocked: ReturnType<typeof vi.fn>;
  let closed: ReturnType<typeof vi.fn>;

  function render(inputs: { blocked?: boolean; x?: number; y?: number } = {}): void {
    fixture = TestBed.createComponent(CardMenuComponent);
    fixture.componentRef.setInput('x', inputs.x ?? 100);
    fixture.componentRef.setInput('y', inputs.y ?? 120);
    fixture.componentRef.setInput('blocked', inputs.blocked ?? false);
    fixture.componentRef.setInput('label', 'Actions for Alice Smith');
    markBlocked = vi.fn();
    clearBlocked = vi.fn();
    closed = vi.fn();
    fixture.componentInstance.markBlocked.subscribe(markBlocked);
    fixture.componentInstance.clearBlocked.subscribe(clearBlocked);
    fixture.componentInstance.closed.subscribe(closed);
    fixture.detectChanges();
    el = fixture.nativeElement as HTMLElement;
  }
  const items = () => [...el.querySelectorAll<HTMLButtonElement>('[role=menuitem]')];

  beforeEach(() => TestBed.configureTestingModule({ imports: [CardMenuComponent] }));

  it('offers only "Mark as blocked..." for an unblocked card, in a labelled menu', () => {
    render();
    expect(el.querySelector('[role=menu]')?.getAttribute('aria-label')).toBe('Actions for Alice Smith');
    expect(items().map((b) => b.textContent?.trim())).toEqual(['Mark as blocked\u2026']);
    items()[0].click();
    expect(markBlocked).toHaveBeenCalledTimes(1);
    expect(clearBlocked).not.toHaveBeenCalled();
  });

  it('offers "Clear blocked" first, and changing the reason, for a blocked card', () => {
    render({ blocked: true });
    expect(items().map((b) => b.textContent?.trim())).toEqual(['Clear blocked', 'Change blocked reason\u2026']);
    items()[0].click();
    expect(clearBlocked).toHaveBeenCalledTimes(1);
    items()[1].click();
    expect(markBlocked).toHaveBeenCalledTimes(1);
  });

  it('opens at the requested position, nudged back onto the screen', () => {
    render({ x: 50, y: 60 });
    const menu = el.querySelector<HTMLElement>('[role=menu]')!;
    expect(menu.style.left).toBe('50px');
    expect(menu.style.top).toBe('60px');
    render({ x: 100000, y: 100000 });
    const far = el.querySelector<HTMLElement>('[role=menu]')!;
    expect(parseFloat(far.style.left)).toBeLessThan(window.innerWidth);
    expect(parseFloat(far.style.top)).toBeLessThan(window.innerHeight);
  });

  it('closes on Escape, on a press outside, on scroll and on resize, but not on a press inside', () => {
    render();
    document.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape' }));
    expect(closed).toHaveBeenCalledTimes(1);

    items()[0].dispatchEvent(new MouseEvent('mousedown', { bubbles: true }));
    expect(closed).toHaveBeenCalledTimes(1);

    document.body.dispatchEvent(new MouseEvent('mousedown', { bubbles: true }));
    expect(closed).toHaveBeenCalledTimes(2);

    window.dispatchEvent(new Event('scroll'));
    expect(closed).toHaveBeenCalledTimes(3);
    window.dispatchEvent(new Event('resize'));
    expect(closed).toHaveBeenCalledTimes(4);
  });

  it('moves focus to the first item so the menu is keyboard-usable', async () => {
    render();
    document.body.appendChild(el);
    await Promise.resolve();
    expect(document.activeElement).toBe(items()[0]);
    el.remove();
  });
});
