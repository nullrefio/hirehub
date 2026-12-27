import { ComponentFixture, TestBed } from '@angular/core/testing';
import { PaginatorComponent } from './paginator';

describe('PaginatorComponent', () => {
  let fixture: ComponentFixture<PaginatorComponent>;
  let el: HTMLElement;

  function setup(inputs: { pageNumber: number; pageSize: number; totalPages: number; totalItems: number; disabled?: boolean }) {
    fixture = TestBed.createComponent(PaginatorComponent);
    for (const [k, v] of Object.entries(inputs)) {
      fixture.componentRef.setInput(k, v);
    }
    fixture.detectChanges();
    el = fixture.nativeElement as HTMLElement;
    return fixture.componentInstance;
  }

  const numberLabels = () =>
    Array.from(el.querySelectorAll('.paginator__numbers .paginator__btn')).map((b) => b.textContent?.trim());
  const sizeLabels = () =>
    Array.from(el.querySelectorAll('.paginator__btn--size')).map((b) => b.textContent?.trim());
  const buttonByText = (text: string) =>
    Array.from(el.querySelectorAll('button')).find((b) => b.textContent?.trim() === text) as HTMLButtonElement;

  beforeEach(() => TestBed.configureTestingModule({ imports: [PaginatorComponent] }));

  it('renders nothing when everything fits on the smallest page size', () => {
    setup({ pageNumber: 1, pageSize: 10, totalPages: 1, totalItems: 10 });
    expect(el.querySelector('nav')).toBeNull();
  });

  it('offers 10/20/50/100 and marks the current size', () => {
    setup({ pageNumber: 1, pageSize: 20, totalPages: 3, totalItems: 45 });
    expect(sizeLabels()).toEqual(['10', '20', '50', '100']);
    expect(buttonByText('20').getAttribute('aria-pressed')).toBe('true');
    expect(buttonByText('50').getAttribute('aria-pressed')).toBe('false');
  });

  it('lists every page number for a short result and marks the current one', () => {
    setup({ pageNumber: 2, pageSize: 20, totalPages: 3, totalItems: 45 });
    expect(numberLabels()).toEqual(['1', '2', '3']);
    expect(el.querySelector('[aria-current="page"]')?.textContent?.trim()).toBe('2');
  });

  it('collapses a long result with a gap, like 1 2 … 10255', () => {
    setup({ pageNumber: 1, pageSize: 20, totalPages: 10255, totalItems: 205100 });
    expect(numberLabels()).toEqual(['1', '2', '10255']);
    expect(el.querySelectorAll('.paginator__gap').length).toBe(1);
  });

  it('disables Previous on the first page and Next on the last', () => {
    setup({ pageNumber: 1, pageSize: 20, totalPages: 3, totalItems: 45 });
    expect(buttonByText('Previous').disabled).toBe(true);
    expect(buttonByText('Next').disabled).toBe(false);
    fixture.componentRef.setInput('pageNumber', 3);
    fixture.detectChanges();
    expect(buttonByText('Previous').disabled).toBe(false);
    expect(buttonByText('Next').disabled).toBe(true);
  });

  it('emits pageChange for Next, Previous and a page number, but not for the current page', () => {
    const c = setup({ pageNumber: 2, pageSize: 20, totalPages: 3, totalItems: 45 });
    const pages: number[] = [];
    c.pageChange.subscribe((p) => pages.push(p));
    buttonByText('Next').click();
    buttonByText('Previous').click();
    buttonByText('3').click();
    buttonByText('2').click();
    expect(pages).toEqual([3, 1, 3]);
  });

  it('emits pageSizeChange for another size only', () => {
    const c = setup({ pageNumber: 1, pageSize: 20, totalPages: 3, totalItems: 45 });
    const sizes: number[] = [];
    c.pageSizeChange.subscribe((s) => sizes.push(s));
    buttonByText('20').click();
    buttonByText('100').click();
    expect(sizes).toEqual([100]);
  });

  it('emits nothing while disabled', () => {
    const c = setup({ pageNumber: 1, pageSize: 20, totalPages: 3, totalItems: 45, disabled: true });
    const spy = vi.fn();
    c.pageChange.subscribe(spy);
    c.pageSizeChange.subscribe(spy);
    el.querySelectorAll('button').forEach((b) => b.click());
    expect(spy).not.toHaveBeenCalled();
  });

  it('describes the visible range for screen readers', () => {
    setup({ pageNumber: 3, pageSize: 20, totalPages: 3, totalItems: 45 });
    expect(el.querySelector('.paginator__status')?.textContent).toBe('Showing 41–45 of 45');
  });
});
