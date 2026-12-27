import { DatePipe } from '@angular/common';
import { Component, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { HotlistModel } from '../../api/models/hotlist-model';
import { SavedViewShareScopeConstants } from '../../api/models/saved-view-share-scope-constants';
import { ButtonComponent } from '../../shared/components/button/button';
import { HintComponent } from '../../shared/components/hint/hint';
import { IconComponent } from '../../shared/components/icon/icon';
import { SkeletonTableComponent } from '../../shared/components/skeleton/skeleton-table';
import { ToastService } from '../../shared/notifications/toast.service';
import { ConfirmService } from '../../shared/services/confirm.service';
import { extractServerErrorMessage } from '../../shared/utils/http-error';
import { HotlistFormDialogComponent } from './hotlist-form-dialog';
import { HotlistService } from './hotlist.service';
import { countsText, scopeLabel } from './hotlist-view';

/**
 * The Hotlists page (Chunk 59b), at `/hotlists`: the caller's own lists and the ones shared with the company. A list is a named, ordered set of candidates, jobs and client contacts
 * ("Hot ICU RNs - available Nov") to call first, email in bulk or export. The counts are what the caller may see; a confidential job or a candidate they may not view is not counted.
 */
@Component({
  selector: 'app-hotlist-list',
  standalone: true,
  imports: [DatePipe, RouterLink, ButtonComponent, HintComponent, IconComponent, SkeletonTableComponent, HotlistFormDialogComponent],
  templateUrl: './hotlist-list.html',
  styleUrl: './hotlist-list.scss',
})
export class HotlistListComponent {
  private readonly service = inject(HotlistService);
  private readonly confirm = inject(ConfirmService);
  private readonly toast = inject(ToastService);

  readonly lists = signal<HotlistModel[]>([]);
  readonly loading = signal(true);
  readonly loadError = signal(false);
  /** undefined = no dialog; null = creating; a list = editing it. */
  readonly editing = signal<HotlistModel | null | undefined>(undefined);

  readonly counts = countsText;
  readonly scope = scopeLabel;
  readonly tenantScope = SavedViewShareScopeConstants.Tenant;

  constructor() {
    this.load();
  }

  load(): void {
    this.loading.set(true);
    this.service.list().subscribe({
      next: (lists) => {
        this.lists.set(lists);
        this.loadError.set(false);
        this.loading.set(false);
      },
      error: () => {
        this.loadError.set(true);
        this.loading.set(false);
      },
    });
  }

  saved(): void {
    this.editing.set(undefined);
    this.load();
  }

  async remove(list: HotlistModel): Promise<void> {
    const ok = await this.confirm.confirmDelete(`hotlist "${list.name}"`, 'The people, jobs and contacts on it are not deleted, only the list.');
    if (!ok) return;
    this.service.delete(list.id).subscribe({
      next: () => {
        this.toast.success('Hotlist deleted.');
        this.load();
      },
      error: (err) => this.toast.error(extractServerErrorMessage(err, "Couldn't delete the hotlist.")),
    });
  }
}
