import { TestBed } from '@angular/core/testing';
import { ShortcutsDialogComponent } from './shortcuts-dialog';

describe('ShortcutsDialogComponent', () => {
  it('lists every shortcut and flags editing ones when the viewer cannot edit', () => {
    TestBed.configureTestingModule({ imports: [ShortcutsDialogComponent] });
    const fixture = TestBed.createComponent(ShortcutsDialogComponent);
    fixture.componentRef.setInput('canEdit', false);
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    expect(el.querySelectorAll('tbody tr').length).toBe(10);
    expect(el.textContent).toContain('Assign the card to me');
    expect(el.querySelectorAll('.shortcuts__note').length).toBe(4);
  });
});
