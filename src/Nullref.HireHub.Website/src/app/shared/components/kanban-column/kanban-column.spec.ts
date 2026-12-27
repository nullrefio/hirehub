import { ComponentFixture, TestBed } from '@angular/core/testing';
import { KanbanCardTicket } from '../kanban-card/kanban-card';
import { KanbanColumnComponent } from './kanban-column';

const ticket = (id: string, over: Partial<KanbanCardTicket> = {}): KanbanCardTicket => ({
  id,
  title: `HH-${id}`,
  candidateId: `c${id}`,
  jobId: 'j1',
  currentStageId: 's1',
  currentStageEnteredAt: '2026-09-01T00:00:00Z',
  integrityFlagged: false,
  candidateName: `Person ${id}`,
  roleTitle: 'ICU Nurse',
  ...over,
});

describe('KanbanColumnComponent header (Chunk 52c)', () => {
  let fixture: ComponentFixture<KanbanColumnComponent>;
  let el: HTMLElement;

  function render(inputs: Record<string, unknown>, tickets: KanbanCardTicket[]): void {
    fixture = TestBed.createComponent(KanbanColumnComponent);
    fixture.componentRef.setInput('title', 'Interview');
    fixture.componentRef.setInput('statusId', 's1');
    fixture.componentRef.setInput('tickets', tickets);
    for (const [k, v] of Object.entries(inputs)) fixture.componentRef.setInput(k, v);
    fixture.detectChanges();
    el = fixture.nativeElement as HTMLElement;
  }
  const header = () => el.querySelector('.kanban-column__header') as HTMLElement;
  const count = () => el.querySelector('.kanban-column__count') as HTMLElement;
  const many = (n: number) => Array.from({ length: n }, (_, i) => ticket(String(i)));

  beforeEach(() => TestBed.configureTestingModule({ imports: [KanbanColumnComponent] }));

  it('shows the plain shown-count with no limit, as before', () => {
    render({ totalCount: 9 }, many(2));
    expect(count().textContent?.trim()).toBe('2');
    expect(header().classList.contains('is-over')).toBe(false);
    expect(el.querySelector('.kanban-column__hint')).toBeNull();
    expect(count().querySelector('app-icon')).toBeNull();
  });

  it('shows count / max when within the limit, with the tooltip and an accessible label', () => {
    render({ maxTickets: 3, totalCount: 3 }, many(3));
    expect(count().textContent?.trim()).toBe('3 / 3');
    expect(count().getAttribute('title')).toBe('3 in Interview, limit 3');
    expect(count().getAttribute('aria-label')).toBe('3 in Interview, limit 3');
    expect(header().classList.contains('is-over')).toBe(false);
  });

  it('goes amber over the maximum, and says so in words and an icon, not colour alone', () => {
    render({ maxTickets: 3, totalCount: 4 }, many(4));
    expect(header().classList.contains('is-over')).toBe(true);
    expect(count().classList.contains('kanban-column__count--over')).toBe(true);
    expect(count().textContent?.trim()).toBe('4 / 3');
    expect(count().getAttribute('title')).toContain('4 in Interview, limit 3');
    expect(count().querySelector('app-icon')).not.toBeNull();
    expect(el.querySelector('.kanban-column__hint')?.textContent?.trim()).toBe('Over limit');
  });

  it('counts the unfiltered total, so a filter cannot make an over-full column look fine', () => {
    render({ maxTickets: 3, totalCount: 5 }, many(1));
    expect(count().textContent?.trim()).toBe('5 / 3');
    expect(header().classList.contains('is-over')).toBe(true);
    expect(el.querySelectorAll('app-kanban-card')).toHaveLength(1);
  });

  it('falls back to the shown count when no total is given (Unmapped column)', () => {
    render({ maxTickets: 3 }, many(2));
    expect(count().textContent?.trim()).toBe('2 / 3');
  });

  it('hints "Below minimum" under the minimum without the amber treatment', () => {
    render({ minTickets: 2, totalCount: 1 }, many(1));
    expect(el.querySelector('.kanban-column__hint')?.textContent?.trim()).toBe('Below minimum');
    expect(header().classList.contains('is-over')).toBe(false);
    expect(count().textContent?.trim()).toBe('1');
    expect(count().getAttribute('title')).toContain('below the minimum');
  });

  it('passes canBlock to the cards, which then offer the menu button', () => {
    render({ canBlock: false }, many(1));
    expect(el.querySelector('.kanban-card__menu-btn')).toBeNull();
    render({ canBlock: true }, many(1));
    expect(el.querySelector('.kanban-card__menu-btn')).not.toBeNull();
  });

  it('re-emits a card menu request', () => {
    render({ canBlock: true }, many(1));
    const seen: unknown[] = [];
    fixture.componentInstance.cardMenuRequested.subscribe((r) => seen.push(r));
    el.querySelector('.kanban-card')!.dispatchEvent(new MouseEvent('contextmenu', { bubbles: true, cancelable: true, clientX: 30, clientY: 40 }));
    expect(seen).toEqual([{ ticket: expect.objectContaining({ id: '0' }), x: 30, y: 40 }]);
  });
});
