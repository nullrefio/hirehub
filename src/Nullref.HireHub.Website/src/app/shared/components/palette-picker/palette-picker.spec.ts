import { ComponentFixture, TestBed } from '@angular/core/testing';
import { PalettePickerComponent } from './palette-picker';

describe('PalettePickerComponent', () => {
  let fixture: ComponentFixture<PalettePickerComponent>;
  let el: HTMLElement;

  function render(inputs: { value?: string; allowNone?: boolean; disabled?: boolean } = {}): void {
    fixture = TestBed.createComponent(PalettePickerComponent);
    fixture.componentRef.setInput('label', 'Job colour');
    fixture.componentRef.setInput('value', inputs.value ?? '');
    fixture.componentRef.setInput('allowNone', inputs.allowNone ?? false);
    fixture.componentRef.setInput('disabled', inputs.disabled ?? false);
    fixture.detectChanges();
    el = fixture.nativeElement as HTMLElement;
  }
  const buttons = () => [...el.querySelectorAll('button')] as HTMLButtonElement[];

  beforeEach(() => TestBed.configureTestingModule({ imports: [PalettePickerComponent] }));

  it('shows the eight palette colours, each a button named in words (never colour alone)', () => {
    render();
    expect(buttons().map((b) => b.getAttribute('aria-label'))).toEqual([
      'Job colour: Violet',
      'Job colour: Cyan',
      'Job colour: Blue',
      'Job colour: Slate',
      'Job colour: Amber',
      'Job colour: Teal',
      'Job colour: Rose',
      'Job colour: Green',
    ]);
    expect(buttons().every((b) => !!b.title)).toBe(true);
    expect(el.querySelector('[role="group"]')?.getAttribute('aria-label')).toBe('Job colour');
  });

  it('marks the chosen colour with aria-pressed and a tick', () => {
    render({ value: 'teal' });
    const pressed = buttons().filter((b) => b.getAttribute('aria-pressed') === 'true');
    expect(pressed.map((b) => b.title)).toEqual(['Teal']);
    expect(pressed[0].textContent).toContain('✓');
  });

  it('offers None only when allowed, and shows it chosen for an empty value', () => {
    render();
    expect(buttons().some((b) => b.title === 'None')).toBe(false);
    render({ allowNone: true, value: '' });
    const none = buttons().find((b) => b.title === 'None')!;
    expect(none.getAttribute('aria-pressed')).toBe('true');
    expect(none.getAttribute('aria-label')).toBe('Job colour: none');
  });

  it('emits the key for a swatch and an empty string for None', () => {
    render({ allowNone: true, value: 'teal' });
    const emitted: string[] = [];
    fixture.componentInstance.valueChange.subscribe((v) => emitted.push(v));
    buttons().find((b) => b.title === 'Rose')!.click();
    buttons().find((b) => b.title === 'None')!.click();
    expect(emitted).toEqual(['rose', '']);
  });

  it('a disabled picker disables every button and emits nothing', () => {
    render({ disabled: true, allowNone: true });
    const emitted: string[] = [];
    fixture.componentInstance.valueChange.subscribe((v) => emitted.push(v));
    expect(buttons().every((b) => b.disabled)).toBe(true);
    buttons()[0].click();
    expect(emitted).toEqual([]);
  });
});
