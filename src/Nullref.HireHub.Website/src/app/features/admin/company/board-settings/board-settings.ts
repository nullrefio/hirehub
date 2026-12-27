import { CdkDrag, CdkDragDrop, CdkDragHandle, CdkDropList, moveItemInArray } from '@angular/cdk/drag-drop';
import { Component, computed, EventEmitter, inject, Input, OnChanges, OnInit, Output, signal } from '@angular/core';
import { catchError, of } from 'rxjs';
import { BoardCardColorModeConstants } from '../../../../api/models/board-card-color-mode-constants';
import { BoardCardPillConstants } from '../../../../api/models/board-card-pill-constants';
import { ButtonComponent } from '../../../../shared/components/button/button';
import { CardComponent } from '../../../../shared/components/card/card';
import { COLOUR_MODE_LABELS, COLOUR_MODES, PILL_LABELS } from '../../../../shared/components/kanban-card/card-colour';
import { PalettePickerComponent } from '../../../../shared/components/palette-picker/palette-picker';
import { BoardColourRule } from '../../../../shared/models/board-colour';
import { Company } from '../../../../shared/models/company';
import { SavedView } from '../../../../shared/models/saved-view';
import { ToastService } from '../../../../shared/notifications/toast.service';
import { BoardColourService } from '../../../../shared/services/board-colour.service';
import { ConfirmService } from '../../../../shared/services/confirm.service';
import { SavedViewService } from '../../../../shared/services/saved-view.service';
import { BOARD_PALETTE } from '../../../../shared/utils/board-palette';
import { extractServerErrorMessage } from '../../../../shared/utils/http-error';
import { CompanyService } from '../company.service';

/** The same caps the server enforces (BoardCardPillRules.MaxPills, BoardSignalsService.MaxColorRules). */
export const MAX_BOARD_PILLS = 3;
export const MAX_BOARD_COLOUR_RULES = 10;

/** What a card's colour bar means by default, which pills a card shows, and the colour rules (Chunk 52d). Mode and pills are saved with
 * the company (the Save button); rules apply the moment they change, through their own endpoints. */
@Component({
  selector: 'app-board-settings',
  standalone: true,
  imports: [CdkDropList, CdkDrag, CdkDragHandle, ButtonComponent, CardComponent, PalettePickerComponent],
  templateUrl: './board-settings.html',
  styleUrl: './board-settings.scss',
})
export class BoardSettingsComponent implements OnInit, OnChanges {
  /** The last saved company: saving mode and pills sends it back whole with just those two fields changed (PUT /company replaces every field). */
  @Input({ required: true }) company!: Company;
  /** The company as saved, after a successful save. */
  @Output() saved = new EventEmitter<Company>();

  private readonly companyService = inject(CompanyService);
  private readonly boardColourService = inject(BoardColourService);
  private readonly savedViewService = inject(SavedViewService);
  private readonly toast = inject(ToastService);
  private readonly confirmService = inject(ConfirmService);

  protected readonly modes = COLOUR_MODES;
  protected readonly modeLabels = COLOUR_MODE_LABELS;
  protected readonly pillLabels = PILL_LABELS;
  protected readonly maxPills = MAX_BOARD_PILLS;
  protected readonly maxRules = MAX_BOARD_COLOUR_RULES;

  readonly mode = signal<BoardCardColorModeConstants>(BoardCardColorModeConstants.StageTime);
  /** The chosen pills in order; empty = the default priority. */
  readonly pills = signal<BoardCardPillConstants[]>([]);
  readonly savingSettings = signal(false);

  readonly rules = signal<BoardColourRule[]>([]);
  readonly rulesLoading = signal(true);
  readonly rulesLoadFailed = signal(false);
  /** Set while a rule call is in flight; buttons that change rules are disabled meanwhile. */
  readonly ruleBusy = signal(false);
  private readonly views = signal<SavedView[]>([]);

  readonly newViewId = signal('');
  readonly newColour = signal<string>(BOARD_PALETTE[0].key);

  /** Pills that can still be added: not Blocked (a blocked card always shows it), not already chosen. */
  readonly addablePills = computed(() =>
    Object.values(BoardCardPillConstants).filter(
      (p) => p !== BoardCardPillConstants.Blocked && !this.pills().includes(p),
    ),
  );

  /** Only company-shared views can drive a colour (a private one would colour cards for its owner alone), and one rule per view. */
  readonly availableViews = computed(() => {
    const used = new Set(this.rules().map((r) => r.savedViewId));
    return this.views().filter((v) => v.shareScope === 'Tenant' && !used.has(v.id));
  });

  readonly dirty = computed(() => {
    const saved = this.company;
    if (!saved) return false;
    const savedPills = saved.boardCardPills ?? [];
    return (
      this.mode() !== (saved.boardCardColorMode ?? BoardCardColorModeConstants.StageTime) ||
      this.pills().length !== savedPills.length ||
      this.pills().some((p, i) => p !== savedPills[i])
    );
  });

  ngOnChanges(): void {
    this.mode.set(this.company?.boardCardColorMode ?? BoardCardColorModeConstants.StageTime);
    this.pills.set([...(this.company?.boardCardPills ?? [])]);
  }

  ngOnInit(): void {
    this.boardColourService
      .list()
      .pipe(
        catchError(() => {
          this.rulesLoadFailed.set(true);
          return of([] as BoardColourRule[]);
        }),
      )
      .subscribe((rules) => {
        this.rules.set([...rules].sort((a, b) => a.ordinal - b.ordinal));
        this.rulesLoading.set(false);
      });
    this.savedViewService
      .listBoardViews()
      .pipe(catchError(() => of([] as SavedView[])))
      .subscribe((views) => this.views.set(views));
  }

  // --- Mode and pills ---

  setMode(mode: string): void {
    this.mode.set(mode as BoardCardColorModeConstants);
  }

  addPill(value: string): void {
    if (!value || this.pills().length >= MAX_BOARD_PILLS) return;
    this.pills.update((p) => [...p, value as BoardCardPillConstants]);
  }

  removePill(index: number): void {
    this.pills.update((p) => p.filter((_, i) => i !== index));
  }

  movePill(index: number, by: -1 | 1): void {
    const to = index + by;
    if (to < 0 || to >= this.pills().length) return;
    this.pills.update((p) => {
      const next = [...p];
      moveItemInArray(next, index, to);
      return next;
    });
  }

  useDefaultPills(): void {
    this.pills.set([]);
  }

  saveSettings(): void {
    if (this.savingSettings()) return;
    this.savingSettings.set(true);
    const payload: Company = {
      ...this.company,
      boardCardColorMode: this.mode(),
      boardCardPills: this.pills().length > 0 ? this.pills() : null,
    };
    this.companyService.update(payload).subscribe({
      next: () => {
        this.savingSettings.set(false);
        this.toast.success('Board card settings saved.');
        this.saved.emit(payload);
      },
      error: (err) => {
        this.savingSettings.set(false);
        this.toast.error(extractServerErrorMessage(err, "Couldn't save the board card settings. Please try again."));
      },
    });
  }

  // --- Colour rules ---

  viewLabel(rule: BoardColourRule): string {
    return rule.savedViewName || 'Saved view';
  }

  addRule(): void {
    const savedViewId = this.newViewId();
    if (!savedViewId || this.ruleBusy() || this.rules().length >= MAX_BOARD_COLOUR_RULES) return;
    this.ruleBusy.set(true);
    this.boardColourService.create({ savedViewId, colorKey: this.newColour() }).subscribe({
      next: (rule) => {
        this.ruleBusy.set(false);
        this.rules.update((r) => [...r, rule]);
        this.newViewId.set('');
      },
      error: (err) => this.failRule(err, "Couldn't add the colour rule."),
    });
  }

  setRuleColour(rule: BoardColourRule, colorKey: string): void {
    if (!colorKey || colorKey === rule.colorKey || this.ruleBusy()) return;
    this.ruleBusy.set(true);
    this.boardColourService.update(rule.id, { savedViewId: rule.savedViewId, colorKey }).subscribe({
      next: (updated) => {
        this.ruleBusy.set(false);
        this.rules.update((all) => all.map((r) => (r.id === updated.id ? updated : r)));
      },
      error: (err) => this.failRule(err, "Couldn't change the colour."),
    });
  }

  async deleteRule(rule: BoardColourRule): Promise<void> {
    if (this.ruleBusy()) return;
    if (!(await this.confirmService.confirmDelete(`colour rule "${this.viewLabel(rule)}"`))) return;
    this.ruleBusy.set(true);
    this.boardColourService.delete(rule.id).subscribe({
      next: () => {
        this.ruleBusy.set(false);
        this.rules.update((all) => all.filter((r) => r.id !== rule.id));
      },
      error: (err) => this.failRule(err, "Couldn't delete the colour rule."),
    });
  }

  dropRule(event: CdkDragDrop<BoardColourRule[]>): void {
    this.moveRule(event.previousIndex, event.currentIndex);
  }

  moveRule(from: number, to: number): void {
    if (this.ruleBusy() || from === to || to < 0 || to >= this.rules().length) return;
    const before = this.rules();
    const next = [...before];
    moveItemInArray(next, from, to);
    this.rules.set(next); // optimistic; put back if the server refuses
    this.ruleBusy.set(true);
    this.boardColourService.reorder(next.map((r) => r.id)).subscribe({
      next: (ordered) => {
        this.ruleBusy.set(false);
        this.rules.set([...ordered].sort((a, b) => a.ordinal - b.ordinal));
      },
      error: (err) => {
        this.rules.set(before);
        this.failRule(err, "Couldn't change the order.");
      },
    });
  }

  private failRule(err: unknown, fallback: string): void {
    this.ruleBusy.set(false);
    this.toast.error(extractServerErrorMessage(err, fallback));
  }
}
