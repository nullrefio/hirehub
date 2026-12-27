import { TestBed } from '@angular/core/testing';
import { Component } from '@angular/core';
import { PageHelpService } from '../../help/page-help.service';
import { ModalComponent } from '../modal/modal';
import { PageHelpComponent } from './page-help';

@Component({
  standalone: true,
  imports: [PageHelpComponent, ModalComponent],
  template: `<app-modal title="Dialog"><div class="wrap"><app-page-help key="integrations-new-client" [page]="false" /></div></app-modal>`,
})
class InModalHostComponent {}

@Component({
  standalone: true,
  imports: [PageHelpComponent],
  template: `<app-page-help key="integrations" /><app-page-help key="nope-not-a-key" />`,
})
class HostComponent {}

describe('PageHelpComponent', () => {
  function create() {
    TestBed.configureTestingModule({ imports: [HostComponent] });
    const fixture = TestBed.createComponent(HostComponent);
    fixture.detectChanges();
    return { fixture, el: fixture.nativeElement as HTMLElement };
  }

  it('renders a button only for known keys and opens a popup with the help text', () => {
    const { fixture, el } = create();
    const buttons = el.querySelectorAll<HTMLButtonElement>('.page-help__btn');
    expect(buttons.length).toBe(1);
    buttons[0].click();
    fixture.detectChanges();
    const dialog = document.querySelector('.page-help');
    expect(dialog?.textContent).toContain('What this is');
    expect(dialog?.textContent).toContain('integration client');
  });

  it('opens when the sidebar asks for the current page help', () => {
    const { fixture } = create();
    const service = TestBed.inject(PageHelpService);
    expect(service.current()).toBe('nope-not-a-key');
    service.register('integrations');
    service.openCurrent();
    fixture.detectChanges();
    TestBed.tick();
    fixture.detectChanges();
    expect(document.querySelector('.page-help')).not.toBeNull();
  });

  it('moves into the dialog header, left of the close button, when declared inside a modal', () => {
    TestBed.configureTestingModule({ imports: [InModalHostComponent] });
    const fixture = TestBed.createComponent(InModalHostComponent);
    fixture.detectChanges();
    TestBed.tick();
    const el = fixture.nativeElement as HTMLElement;
    const actions = el.querySelector('.modal__header-actions');
    expect(actions?.querySelector('.page-help__btn')).not.toBeNull();
    expect(el.querySelector('.modal__body .page-help__btn')).toBeNull();
    const end = el.querySelector('.modal__header-end') as HTMLElement;
    expect(end.children[0]).toBe(actions);
    expect(end.children[1].classList.contains('modal__close')).toBe(true);
    expect((el.querySelector('.wrap') as HTMLElement).style.display).toBe('none');
  });
});
