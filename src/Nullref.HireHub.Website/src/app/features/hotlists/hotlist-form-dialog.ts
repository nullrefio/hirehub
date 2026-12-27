import { Component, EventEmitter, Input, OnInit, Output, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { HotlistModel } from '../../api/models/hotlist-model';
import { SavedViewShareScopeConstants } from '../../api/models/saved-view-share-scope-constants';
import { ButtonComponent } from '../../shared/components/button/button';
import { FormFieldComponent } from '../../shared/components/form-field/form-field';
import { ModalComponent } from '../../shared/components/modal/modal';
import { ToastService } from '../../shared/notifications/toast.service';
import { extractServerErrorMessage } from '../../shared/utils/http-error';
import { HotlistService } from './hotlist.service';

/** Creates a hotlist or renames / re-shares one (Chunk 59b). A name is unique among the owner's lists; the server answers 409 `hotlist_name_taken` otherwise. */
@Component({
  selector: 'app-hotlist-form-dialog',
  standalone: true,
  imports: [ReactiveFormsModule, ModalComponent, FormFieldComponent, ButtonComponent],
  template: `
    <app-modal [title]="hotlist ? 'Edit hotlist' : 'New hotlist'" size="md" (closed)="closed.emit()">
      <form [formGroup]="form" (ngSubmit)="submit()" data-testid="hotlist-form">
        <app-form-field label="Name" [error]="nameError()">
          <input type="text" formControlName="name" maxlength="120" aria-label="Name" placeholder="Hot ICU RNs - available Nov" data-testid="hotlist-name" />
        </app-form-field>
        <app-form-field label="Description">
          <textarea rows="2" formControlName="description" maxlength="1000" aria-label="Description" data-testid="hotlist-description"></textarea>
        </app-form-field>
        <app-form-field label="Who can see it" hint="A shared list is visible to everyone in the company; only you can change it.">
          <select formControlName="shareScope" aria-label="Who can see it" data-testid="hotlist-scope">
            <option [value]="scopes.Private">Only me</option>
            <option [value]="scopes.Tenant">Everyone in the company</option>
          </select>
        </app-form-field>
        @if (error()) {
          <p class="hotlist-form__error" role="alert" data-testid="hotlist-form-error">{{ error() }}</p>
        }
        <div class="modal-actions">
          <app-button type="button" variant="ghost" (clicked)="closed.emit()">Cancel</app-button>
          <app-button type="submit" [disabled]="saving()" data-testid="hotlist-save">{{ saving() ? 'Saving…' : hotlist ? 'Save changes' : 'Create hotlist' }}</app-button>
        </div>
      </form>
    </app-modal>
  `,
  styles: [
    `
      .hotlist-form__error {
        margin: 0 0 var(--space-3, 0.75rem);
        color: var(--color-danger, #b42318);
      }
    `,
  ],
})
export class HotlistFormDialogComponent implements OnInit {
  /** Set to edit; leave out to create. */
  @Input() hotlist: HotlistModel | null = null;
  @Output() saved = new EventEmitter<HotlistModel>();
  @Output() closed = new EventEmitter<void>();

  private readonly fb = inject(FormBuilder);
  private readonly service = inject(HotlistService);
  private readonly toast = inject(ToastService);

  readonly scopes = SavedViewShareScopeConstants;
  readonly saving = signal(false);
  readonly error = signal<string | null>(null);
  readonly submitted = signal(false);

  readonly form = this.fb.nonNullable.group({
    name: ['', Validators.required],
    description: [''],
    shareScope: [SavedViewShareScopeConstants.Private as SavedViewShareScopeConstants],
  });

  ngOnInit(): void {
    const h = this.hotlist;
    if (h) this.form.patchValue({ name: h.name, description: h.description ?? '', shareScope: h.shareScope });
  }

  nameError(): string | null {
    return this.submitted() && !this.form.controls.name.value.trim() ? 'Enter a name.' : null;
  }

  submit(): void {
    this.submitted.set(true);
    if (this.saving() || this.nameError()) return;
    this.saving.set(true);
    this.error.set(null);
    const v = this.form.getRawValue();
    const model = { name: v.name.trim(), description: v.description.trim() || null, shareScope: v.shareScope };
    const request = this.hotlist ? this.service.update(this.hotlist.id, model) : this.service.create(model);
    request.subscribe({
      next: (saved) => {
        this.saving.set(false);
        this.toast.success(this.hotlist ? 'Hotlist updated.' : 'Hotlist created.');
        this.saved.emit(saved);
      },
      error: (err) => {
        this.saving.set(false);
        this.error.set(extractServerErrorMessage(err, "Couldn't save the hotlist."));
      },
    });
  }
}
