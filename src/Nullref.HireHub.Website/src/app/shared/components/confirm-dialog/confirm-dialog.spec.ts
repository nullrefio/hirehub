import { TestBed } from '@angular/core/testing';
import { ConfirmDialogComponent } from './confirm-dialog';
import { ConfirmService } from '../../services/confirm.service';

describe('ConfirmDialogComponent', () => {
  function create() {
    TestBed.configureTestingModule({ imports: [ConfirmDialogComponent] });
    const fixture = TestBed.createComponent(ConfirmDialogComponent);
    const service = TestBed.inject(ConfirmService);
    fixture.detectChanges();
    return { fixture, service, el: fixture.nativeElement as HTMLElement };
  }

  const buttons = (el: HTMLElement) => Array.from(el.querySelectorAll<HTMLButtonElement>('.modal button.btn'));

  it('renders nothing until a confirmation is requested', () => {
    const { el } = create();
    expect(el.querySelector('[role="dialog"]')).toBeNull();
  });

  it('shows the title, message and a danger-styled confirm button; confirm resolves true', async () => {
    const { fixture, service, el } = create();
    const result = service.confirmDelete('field "Salary"');
    fixture.detectChanges();
    expect(el.querySelector('.modal__title')?.textContent).toContain('Delete field "Salary"?');
    expect(el.querySelector('.confirm-dialog__message')?.textContent).toContain('permanently delete');
    const [cancel, confirm] = buttons(el);
    expect(cancel.textContent?.trim()).toBe('Cancel');
    expect(confirm.textContent?.trim()).toBe('Delete');
    expect(confirm.className).toContain('btn--danger');
    confirm.click();
    expect(await result).toBe(true);
    fixture.detectChanges();
    expect(el.querySelector('[role="dialog"]')).toBeNull();
  });

  it('Cancel, the close button and Escape all resolve false', async () => {
    const { fixture, service, el } = create();

    let result = service.confirmDelete('x');
    fixture.detectChanges();
    buttons(el)[0].click();
    expect(await result).toBe(false);
    fixture.detectChanges();

    result = service.confirmDelete('x');
    fixture.detectChanges();
    el.querySelector<HTMLButtonElement>('.modal__close')!.click();
    expect(await result).toBe(false);
    fixture.detectChanges();

    result = service.confirmDelete('x');
    fixture.detectChanges();
    document.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape' }));
    expect(await result).toBe(false);
  });

  it('focuses Cancel (the safe choice) for destructive prompts', async () => {
    const { fixture, service, el } = create();
    void service.confirmDelete('x');
    fixture.detectChanges();
    await Promise.resolve();
    expect(document.activeElement).toBe(buttons(el)[0]);
    service.resolve(false);
  });
});
