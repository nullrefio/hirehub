import { HttpErrorResponse } from '@angular/common/http';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Observable, of, Subject, throwError } from 'rxjs';
import { BoardCardColorModeConstants } from '../../../../api/models/board-card-color-mode-constants';
import { BoardCardPillConstants } from '../../../../api/models/board-card-pill-constants';
import { BoardColourRule } from '../../../../shared/models/board-colour';
import { Company } from '../../../../shared/models/company';
import { SavedView } from '../../../../shared/models/saved-view';
import { ToastService } from '../../../../shared/notifications/toast.service';
import { BoardColourService } from '../../../../shared/services/board-colour.service';
import { ConfirmService } from '../../../../shared/services/confirm.service';
import { SavedViewService } from '../../../../shared/services/saved-view.service';
import { CompanyService } from '../company.service';
import { BoardSettingsComponent } from './board-settings';

const rule = (id: string, ordinal: number, over: Partial<BoardColourRule> = {}): BoardColourRule => ({
  id,
  savedViewId: `v-${id}`,
  savedViewName: `View ${id}`,
  colorKey: 'teal',
  ordinal,
  ...over,
});

const view = (id: string, shareScope: 'Private' | 'Tenant' = 'Tenant'): SavedView => ({
  id,
  name: `Shared ${id}`,
  ownerUserId: 'u1',
  shareScope,
  subject: 'TicketBoard',
});

const company = { id: 'co1', name: 'Acme', boardCardColorMode: BoardCardColorModeConstants.StageTime, boardCardPills: null } as Company;

describe('BoardSettingsComponent', () => {
  const list = vi.fn<() => Observable<BoardColourRule[]>>();
  const create = vi.fn();
  const update = vi.fn();
  const del = vi.fn();
  const reorder = vi.fn();
  const listViews = vi.fn<() => Observable<SavedView[]>>();
  const companyUpdate = vi.fn();
  const toast = { success: vi.fn(), error: vi.fn() };
  const confirmDelete = vi.fn<() => Promise<boolean>>();

  let fixture: ComponentFixture<BoardSettingsComponent>;
  let c: BoardSettingsComponent;
  let el: HTMLElement;

  function create_(over: Partial<Company> = {}): void {
    TestBed.configureTestingModule({
      imports: [BoardSettingsComponent],
      providers: [
        { provide: BoardColourService, useValue: { list, create, update, delete: del, reorder } },
        { provide: SavedViewService, useValue: { listBoardViews: listViews } },
        { provide: CompanyService, useValue: { update: companyUpdate } },
        { provide: ToastService, useValue: toast },
        { provide: ConfirmService, useValue: { confirmDelete } },
      ],
    });
    fixture = TestBed.createComponent(BoardSettingsComponent);
    fixture.componentRef.setInput('company', { ...company, ...over });
    fixture.detectChanges();
    c = fixture.componentInstance;
    el = fixture.nativeElement as HTMLElement;
  }
  const rows = () => [...el.querySelectorAll('.board-settings__row--rule')] as HTMLElement[];
  const ruleNames = () => rows().map((r) => r.querySelector('.board-settings__name')?.textContent?.trim());
  const button = (label: string) => el.querySelector(`button[aria-label="${label}"]`) as HTMLButtonElement;

  beforeEach(() => {
    [list, create, update, del, reorder, listViews, companyUpdate, toast.success, toast.error, confirmDelete].forEach((f) => f.mockReset());
    list.mockReturnValue(of([]));
    listViews.mockReturnValue(of([view('a'), view('b'), view('p', 'Private')]));
    confirmDelete.mockResolvedValue(true);
  });

  describe('colour mode and pills', () => {
    it('starts from the saved company', () => {
      create_({ boardCardColorMode: BoardCardColorModeConstants.Recruiter, boardCardPills: [BoardCardPillConstants.Tags] });
      expect(c.mode()).toBe(BoardCardColorModeConstants.Recruiter);
      expect(c.pills()).toEqual([BoardCardPillConstants.Tags]);
      expect(c.dirty()).toBe(false);
    });

    it('offers every colour mode, named in words', () => {
      create_();
      const labels = [...el.querySelectorAll('select')[0].querySelectorAll('option')].map((o) => o.textContent?.trim());
      expect(labels).toEqual(['Time in stage', 'Source', 'Specialty', 'Recruiter', 'Rules', 'None']);
    });

    it('saves the company with only the mode and pills changed', () => {
      companyUpdate.mockReturnValue(of(company));
      create_();
      const saved: Company[] = [];
      c.saved.subscribe((x) => saved.push(x));
      c.setMode('Source');
      c.addPill('Shift');
      expect(c.dirty()).toBe(true);
      c.saveSettings();
      expect(companyUpdate).toHaveBeenCalledWith({
        ...company,
        boardCardColorMode: BoardCardColorModeConstants.Source,
        boardCardPills: [BoardCardPillConstants.Shift],
      });
      expect(toast.success).toHaveBeenCalled();
      expect(saved).toHaveLength(1);
      expect(saved[0].boardCardColorMode).toBe(BoardCardColorModeConstants.Source);
    });

    it('saves "no pills chosen" as null, the standard priority', () => {
      companyUpdate.mockReturnValue(of(company));
      create_({ boardCardPills: [BoardCardPillConstants.Tags] });
      c.useDefaultPills();
      c.saveSettings();
      expect(companyUpdate.mock.calls[0][0].boardCardPills).toBeNull();
    });

    it('caps the chosen pills at three and never offers Blocked or a pill twice', () => {
      create_();
      expect(c.addablePills()).not.toContain(BoardCardPillConstants.Blocked);
      c.addPill('Tags');
      c.addPill('Shift');
      c.addPill('Offer');
      c.addPill('StartDate');
      expect(c.pills()).toEqual(['Tags', 'Shift', 'Offer']);
      expect(c.addablePills()).not.toContain(BoardCardPillConstants.Tags);
      fixture.detectChanges();
      expect(el.textContent).not.toContain('Add a pill');
    });

    it('reorders and removes pills; the buttons at the ends are disabled', () => {
      create_({ boardCardPills: [BoardCardPillConstants.Tags, BoardCardPillConstants.Shift, BoardCardPillConstants.Offer] });
      expect(button('Move Tags up').disabled).toBe(true);
      expect(button('Move Offer status down').disabled).toBe(true);
      button('Move Shift up').click();
      expect(c.pills()).toEqual(['Shift', 'Tags', 'Offer']);
      c.movePill(0, -1);
      expect(c.pills()).toEqual(['Shift', 'Tags', 'Offer']);
      fixture.detectChanges();
      button('Remove Tags').click();
      expect(c.pills()).toEqual(['Shift', 'Offer']);
    });

    it('toasts the server message when saving fails, and keeps the choice', () => {
      companyUpdate.mockReturnValue(throwError(() => new HttpErrorResponse({ status: 400, error: { message: 'At most 3 pills can be chosen.' } })));
      create_();
      c.setMode('None');
      c.saveSettings();
      expect(toast.error).toHaveBeenCalledWith('At most 3 pills can be chosen.');
      expect(c.mode()).toBe(BoardCardColorModeConstants.None);
      expect(c.savingSettings()).toBe(false);
    });

    it('ignores a second save while one is in flight', () => {
      const pending = new Subject<Company>();
      companyUpdate.mockReturnValue(pending);
      create_();
      c.setMode('None');
      c.saveSettings();
      c.saveSettings();
      expect(companyUpdate).toHaveBeenCalledTimes(1);
    });
  });

  describe('colour rules', () => {
    it('lists the rules in priority order', () => {
      list.mockReturnValue(of([rule('b', 1), rule('a', 0)]));
      create_();
      expect(ruleNames()).toEqual(['View a', 'View b']);
    });

    it('says so when the rules cannot be loaded', () => {
      list.mockReturnValue(throwError(() => new Error('500')));
      create_();
      expect(el.querySelector('[role="alert"]')?.textContent).toContain("Couldn't load the colour rules");
    });

    it('offers only company-shared views, and not ones that already have a rule', () => {
      list.mockReturnValue(of([rule('a', 0, { savedViewId: 'a' })]));
      create_();
      expect(c.availableViews().map((v) => v.id)).toEqual(['b']);
    });

    it('adds a rule with the chosen view and colour', () => {
      create.mockReturnValue(of(rule('n', 0, { savedViewId: 'a', colorKey: 'rose' })));
      create_();
      c.newViewId.set('a');
      c.newColour.set('rose');
      c.addRule();
      expect(create).toHaveBeenCalledWith({ savedViewId: 'a', colorKey: 'rose' });
      expect(c.rules().map((r) => r.id)).toEqual(['n']);
      expect(c.newViewId()).toBe('');
    });

    it('does not add without a view', () => {
      create_();
      c.addRule();
      expect(create).not.toHaveBeenCalled();
    });

    it('stops at ten rules', () => {
      list.mockReturnValue(of(Array.from({ length: 10 }, (_, i) => rule(`r${i}`, i))));
      create_();
      c.newViewId.set('a');
      c.addRule();
      expect(create).not.toHaveBeenCalled();
      expect(el.textContent).toContain('The limit of 10 rules is reached');
    });

    it('toasts the server message when adding fails (a private view, for one)', () => {
      create.mockReturnValue(throwError(() => new HttpErrorResponse({ status: 400, error: { message: 'Only shared views can be used.' } })));
      create_();
      c.newViewId.set('a');
      c.addRule();
      expect(toast.error).toHaveBeenCalledWith('Only shared views can be used.');
      expect(c.rules()).toEqual([]);
      expect(c.ruleBusy()).toBe(false);
    });

    it('changes a rule colour from its swatches', () => {
      list.mockReturnValue(of([rule('a', 0)]));
      update.mockReturnValue(of(rule('a', 0, { colorKey: 'rose' })));
      create_();
      (el.querySelector('button[aria-label="Colour for View a: Rose"]') as HTMLButtonElement).click();
      expect(update).toHaveBeenCalledWith('a', { savedViewId: 'v-a', colorKey: 'rose' });
      expect(c.rules()[0].colorKey).toBe('rose');
    });

    it('does not call the server for the colour it already has', () => {
      list.mockReturnValue(of([rule('a', 0)]));
      create_();
      c.setRuleColour(c.rules()[0], 'teal');
      expect(update).not.toHaveBeenCalled();
    });

    it('deletes a rule only after confirming', async () => {
      list.mockReturnValue(of([rule('a', 0), rule('b', 1)]));
      del.mockReturnValue(of(undefined));
      create_();
      confirmDelete.mockResolvedValueOnce(false);
      await c.deleteRule(c.rules()[0]);
      expect(del).not.toHaveBeenCalled();
      await c.deleteRule(c.rules()[0]);
      expect(del).toHaveBeenCalledWith('a');
      expect(c.rules().map((r) => r.id)).toEqual(['b']);
    });

    it('toasts when a delete fails and keeps the rule', async () => {
      list.mockReturnValue(of([rule('a', 0)]));
      del.mockReturnValue(throwError(() => new HttpErrorResponse({ status: 500 })));
      create_();
      await c.deleteRule(c.rules()[0]);
      expect(toast.error).toHaveBeenCalledWith("Couldn't delete the colour rule.");
      expect(c.rules()).toHaveLength(1);
    });

    it('reorders with the arrows: sends every id in the new order', () => {
      list.mockReturnValue(of([rule('a', 0), rule('b', 1), rule('c', 2)]));
      reorder.mockReturnValue(of([rule('b', 0), rule('a', 1), rule('c', 2)]));
      create_();
      expect(button('Move View a up').disabled).toBe(true);
      expect(button('Move View c down').disabled).toBe(true);
      button('Move View a down').click();
      expect(reorder).toHaveBeenCalledWith(['b', 'a', 'c']);
      expect(c.rules().map((r) => r.id)).toEqual(['b', 'a', 'c']);
    });

    it('reorders by drag: the drop moves the rule and sends the new order', () => {
      list.mockReturnValue(of([rule('a', 0), rule('b', 1), rule('c', 2)]));
      reorder.mockReturnValue(of([rule('c', 0), rule('a', 1), rule('b', 2)]));
      create_();
      c.dropRule({ previousIndex: 2, currentIndex: 0 } as never);
      expect(reorder).toHaveBeenCalledWith(['c', 'a', 'b']);
    });

    it('puts the old order back and toasts when a reorder fails', () => {
      list.mockReturnValue(of([rule('a', 0), rule('b', 1)]));
      reorder.mockReturnValue(throwError(() => new HttpErrorResponse({ status: 409, error: { message: 'Rules changed.' } })));
      create_();
      c.moveRule(0, 1);
      expect(c.rules().map((r) => r.id)).toEqual(['a', 'b']);
      expect(toast.error).toHaveBeenCalledWith('Rules changed.');
      expect(c.ruleBusy()).toBe(false);
    });

    it('ignores a move to the same place or off the ends', () => {
      list.mockReturnValue(of([rule('a', 0), rule('b', 1)]));
      create_();
      c.moveRule(0, 0);
      c.moveRule(0, -1);
      c.moveRule(1, 2);
      expect(reorder).not.toHaveBeenCalled();
    });
  });
});
