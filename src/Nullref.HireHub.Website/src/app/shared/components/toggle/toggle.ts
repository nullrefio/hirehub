import { Component, Input, forwardRef } from '@angular/core';
import { ControlValueAccessor, NG_VALUE_ACCESSOR } from '@angular/forms';

/**
 * A switch-style boolean control for edit forms. Works with `formControlName`/`formControl`.
 * Renders a real `<input type="checkbox" role="switch">` so keyboard and screen-reader behavior
 * come for free; the label text is projected content, the optional `hint` renders beneath it.
 */
@Component({
  selector: 'app-toggle',
  standalone: true,
  templateUrl: './toggle.html',
  styleUrl: './toggle.scss',
  providers: [{ provide: NG_VALUE_ACCESSOR, useExisting: forwardRef(() => ToggleComponent), multi: true }],
})
export class ToggleComponent implements ControlValueAccessor {
  @Input() hint?: string;

  protected checked = false;
  protected disabled = false;

  private onChange: (value: boolean) => void = () => {
    // replaced by registerOnChange
  };
  private onTouched: () => void = () => {
    // replaced by registerOnTouched
  };

  writeValue(value: boolean | null): void {
    this.checked = !!value;
  }

  registerOnChange(fn: (value: boolean) => void): void {
    this.onChange = fn;
  }

  registerOnTouched(fn: () => void): void {
    this.onTouched = fn;
  }

  setDisabledState(isDisabled: boolean): void {
    this.disabled = isDisabled;
  }

  protected onInput(event: Event): void {
    this.checked = (event.target as HTMLInputElement).checked;
    this.onChange(this.checked);
  }

  protected onBlur(): void {
    this.onTouched();
  }
}
