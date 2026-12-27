import { Component, inject } from '@angular/core';
import { ButtonComponent } from '../button/button';
import { ModalComponent } from '../modal/modal';
import { ConfirmService } from '../../services/confirm.service';

/** Renders `ConfirmService`'s pending request. Mounted once in `AppComponent`. */
@Component({
  selector: 'app-confirm-dialog',
  standalone: true,
  imports: [ModalComponent, ButtonComponent],
  templateUrl: './confirm-dialog.html',
  styleUrl: './confirm-dialog.scss',
})
export class ConfirmDialogComponent {
  protected readonly confirmService = inject(ConfirmService);
}
