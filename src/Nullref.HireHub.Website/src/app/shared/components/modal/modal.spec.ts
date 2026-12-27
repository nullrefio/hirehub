import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { ModalComponent } from './modal';

@Component({
  standalone: true,
  imports: [ModalComponent],
  template: `
    <app-modal title="Edit thing" subtitle="Sub" [closeOnBackdrop]="backdrop" (closed)="closes = closes + 1">
      <input id="first" />
      <div class="modal-actions"><button id="save">Save</button></div>
    </app-modal>
  `,
})
class HostComponent {
  backdrop = false;
  closes = 0;
}

describe('ModalComponent', () => {
  function create(backdrop = false) {
    TestBed.configureTestingModule({ imports: [HostComponent] });
    const fixture = TestBed.createComponent(HostComponent);
    fixture.componentInstance.backdrop = backdrop;
    fixture.detectChanges();
    return fixture;
  }

  it('renders the title, subtitle and projected content in an accessible dialog', () => {
    const el = create().nativeElement as HTMLElement;
    const dialog = el.querySelector('[role="dialog"]')!;
    expect(dialog.getAttribute('aria-modal')).toBe('true');
    expect(el.querySelector('.modal__title')?.textContent).toContain('Edit thing');
    expect(el.querySelector('.modal__subtitle')?.textContent).toContain('Sub');
    expect(dialog.getAttribute('aria-labelledby')).toBe(el.querySelector('.modal__title')!.id);
    expect(el.querySelector('#first')).not.toBeNull();
  });

  it('emits closed on the header close button and on Escape', () => {
    const fixture = create();
    const el = fixture.nativeElement as HTMLElement;
    (el.querySelector('.modal__close') as HTMLButtonElement).click();
    expect(fixture.componentInstance.closes).toBe(1);
    document.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape' }));
    expect(fixture.componentInstance.closes).toBe(2);
  });

  it('ignores backdrop clicks by default so typed input is not discarded', () => {
    const fixture = create(false);
    const backdrop = (fixture.nativeElement as HTMLElement).querySelector('.modal__backdrop')!;
    backdrop.dispatchEvent(new MouseEvent('mousedown', { bubbles: true }));
    expect(fixture.componentInstance.closes).toBe(0);
  });

  it('closes on a backdrop mousedown only when closeOnBackdrop is set, never from inside the panel', () => {
    const fixture = create(true);
    const el = fixture.nativeElement as HTMLElement;
    el.querySelector('.modal')!.dispatchEvent(new MouseEvent('mousedown', { bubbles: true }));
    expect(fixture.componentInstance.closes).toBe(0);
    el.querySelector('.modal__backdrop')!.dispatchEvent(new MouseEvent('mousedown', { bubbles: true }));
    expect(fixture.componentInstance.closes).toBe(1);
  });

  it('locks page scroll while open and restores it on destroy', () => {
    document.body.style.overflow = '';
    const fixture = create();
    expect(document.body.style.overflow).toBe('hidden');
    fixture.destroy();
    expect(document.body.style.overflow).toBe('');
  });
});
