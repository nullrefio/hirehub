import { TestBed } from '@angular/core/testing';
import { NEVER, of, throwError } from 'rxjs';
import { BoardCardColorModeConstants } from '../../../api/models/board-card-color-mode-constants';
import { BoardCardPillConstants } from '../../../api/models/board-card-pill-constants';
import { BoardColourService } from '../../../shared/services/board-colour.service';
import { SavedViewService } from '../../../shared/services/saved-view.service';
import { Company } from '../../../shared/models/company';
import { WallboardService } from '../../wallboard/wallboard.service';
import { ToastService } from '../../../shared/notifications/toast.service';
import { CompanyService } from './company.service';
import { CompanyComponent } from './company';

describe('CompanyComponent', () => {
  const company: Company = {
    id: 'co1',
    name: 'Acme',
    website: 'https://acme.io',
    address: '1 Main St',
    logoUrl: 'https://acme.io/logo.png',
    primaryColorHex: '#336699',
    headline: 'Join us',
    careerSiteDescription: 'We build things.',
    automationsEnabled: true,
    guaranteedOutcomeNotificationEnabled: false,
    identityVerificationEnabled: true,
    requireCompensationRangeForPosting: false,
    requireOpeningsForHires: true,
    requireOpeningsForJobs: false,
    retentionPurgeEnabled: true,
    showOutcomeReasonToCandidates: false,
    slaAlertingEnabled: true,
    blockSubmitWhenCredentialsMissing: false,
    feedbackRemindersEnabled: true,
    feedbackReminderAfterHours: 24,
    submittalFeedbackHours: 48,
    submittalOwnershipDays: 90,
    blockDuplicateSubmittals: false,
    wallboardShowsNames: false,
    showHcssMeasureIds: false,
    boardHideClosedAfterDays: 14,
    boardCardColorMode: BoardCardColorModeConstants.StageTime,
    boardCardPills: null,
    localRadiusMiles: 50,
  };
  const svc = { get: vi.fn(), update: vi.fn() };
  const toast = { success: vi.fn(), error: vi.fn() };

  let fixture: ReturnType<typeof TestBed.createComponent<CompanyComponent>>;

  function create(): CompanyComponent {
    TestBed.configureTestingModule({
      imports: [CompanyComponent],
      providers: [
        { provide: CompanyService, useValue: svc },
        { provide: ToastService, useValue: toast },
        { provide: BoardColourService, useValue: { list: () => of([]) } },
        { provide: SavedViewService, useValue: { listBoardViews: () => of([]) } },
        { provide: WallboardService, useValue: { kioskStatus: () => of({ isActive: false }) } },
      ],
    });
    fixture = TestBed.createComponent(CompanyComponent);
    fixture.detectChanges();
    return fixture.componentInstance;
  }

  beforeEach(() => {
    svc.get.mockReset().mockReturnValue(of(company));
    svc.update.mockReset();
    toast.success.mockReset();
    toast.error.mockReset();
  });

  it('patches the form with the loaded company', () => {
    const c = create();
    expect(c.form.getRawValue()).toEqual({ ...company, boardNeverHide: false, localRadiusOff: false });
    expect(c.loadError()).toBe(false);
  });

  it('flags loadError and leaves the form at defaults when loading fails', () => {
    svc.get.mockReturnValue(throwError(() => ({ status: 500 })));
    const c = create();
    expect(c.loadError()).toBe(true);
    expect(c.form.getRawValue().name).toBe('');
    expect(c.form.getRawValue().automationsEnabled).toBe(false);
  });

  it('renders a read-only summary with an Edit button and no form until Edit is clicked', () => {
    create();
    const el: HTMLElement = fixture.nativeElement;
    expect(el.querySelector('form')).toBeNull();
    expect(el.querySelector('app-modal')).toBeNull();
    expect(el.querySelector('.company-page__summary')?.textContent).toContain('Acme');
    expect(el.querySelector('.company-page__summary')?.textContent).toContain('1 Main St');
    const rows = Array.from(el.querySelectorAll('.company-page__settings-table tbody tr'));
    expect(rows).toHaveLength(19);
    expect(rows[2].textContent).toContain('Enable automation rules');
    expect(rows[2].textContent).toContain('On');
    expect(rows[0].textContent).toContain('Off');
  });

  it('opens the editor in a modal, with every toggle, and Cancel closes it without saving', () => {
    const c = create();
    const el: HTMLElement = fixture.nativeElement;
    const edit = Array.from(el.querySelectorAll('button')).find((b) => b.textContent?.trim() === 'Edit');
    edit!.click();
    fixture.detectChanges();
    expect(c.showForm()).toBe(true);
    expect(el.querySelector('app-modal form')).not.toBeNull();
    expect(el.querySelectorAll('app-modal input[type="checkbox"]')).toHaveLength(16);
    const actions = el.querySelector('app-modal form .modal-actions')!;
    expect(Array.from(actions.querySelectorAll('button')).map((b) => b.textContent?.trim())).toEqual([
      'Cancel',
      'Save changes',
    ]);
    c.form.patchValue({ name: 'Edited' });
    c.cancel();
    fixture.detectChanges();
    expect(el.querySelector('app-modal')).toBeNull();
    expect(svc.update).not.toHaveBeenCalled();
    c.startEdit();
    expect(c.form.getRawValue().name).toBe('Acme');
  });

  it('save is blocked when the name is empty', () => {
    const c = create();
    c.form.patchValue({ name: '' });
    c.save();
    expect(svc.update).not.toHaveBeenCalled();
    expect(c.form.controls.name.touched).toBe(true);
    expect(c.saved()).toBe(false);
  });

  it('save sends the full form and reports success', () => {
    svc.update.mockReturnValue(of(company));
    const c = create();
    c.form.patchValue({ name: 'Acme 2', slaAlertingEnabled: false });
    c.save();
    expect(svc.update).toHaveBeenCalledWith({ ...company, name: 'Acme 2', slaAlertingEnabled: false });
    expect(c.saving()).toBe(false);
    expect(c.saved()).toBe(true);
    expect(c.showForm()).toBe(false);
    expect(c.summary().name).toBe('Acme 2');
    expect(toast.success).toHaveBeenCalledWith('Company profile saved.');
  });

  it('save sends the career-site branding back unchanged, and blank branding as null (PUT replaces every field)', () => {
    svc.update.mockReturnValue(of(company));
    const c = create();
    c.save();
    expect(svc.update).toHaveBeenLastCalledWith(company);

    c.form.patchValue({ logoUrl: '  ', primaryColorHex: '', headline: ' ', careerSiteDescription: '' });
    c.save();
    expect(svc.update).toHaveBeenLastCalledWith({
      ...company,
      logoUrl: null,
      primaryColorHex: null,
      headline: null,
      careerSiteDescription: null,
    });
  });

  it('loads a company with no branding into blank branding fields and rejects a malformed colour', () => {
    svc.get.mockReturnValue(of({ ...company, logoUrl: null, primaryColorHex: null, headline: null, careerSiteDescription: null }));
    const c = create();
    expect(c.form.getRawValue().logoUrl).toBe('');
    expect(c.form.getRawValue().headline).toBe('');
    c.form.patchValue({ primaryColorHex: 'blue' });
    c.save();
    expect(svc.update).not.toHaveBeenCalled();
    expect(c.form.controls.primaryColorHex.touched).toBe(true);
  });

  it('shows the feedback reminder switch and delay in the settings summary', () => {
    svc.get.mockReturnValue(of({ ...company, feedbackRemindersEnabled: false, feedbackReminderAfterHours: 48 }));
    create();
    const rows = Array.from((fixture.nativeElement as HTMLElement).querySelectorAll('.company-page__settings-table tbody tr'));
    const reminders = rows.find((r) => r.textContent?.includes('Remind interviewers about overdue interview feedback'));
    expect(reminders?.textContent).toContain('Off');
    const delay = rows.find((r) => r.textContent?.includes('Interview feedback reminder delay'));
    expect(delay?.textContent).toContain('48 hours');
  });

  function hideRow(): string {
    const rows = Array.from((fixture.nativeElement as HTMLElement).querySelectorAll('.company-page__settings-table tbody tr'));
    return rows.find((r) => r.textContent?.includes('Hide finished cards on the board'))?.textContent ?? '';
  }

  it('summarises the board auto-hide setting: a day count, the singular, the default for an omitted value, and never', () => {
    svc.get.mockReturnValue(of({ ...company, boardHideClosedAfterDays: 30 }));
    create();
    expect(hideRow()).toContain('After 30 days');
    fixture.destroy();
    TestBed.resetTestingModule();

    svc.get.mockReturnValue(of({ ...company, boardHideClosedAfterDays: 1 }));
    create();
    expect(hideRow()).toContain('After 1 day');
    fixture.destroy();
    TestBed.resetTestingModule();

    const withoutField: Partial<Company> = { ...company };
    delete withoutField.boardHideClosedAfterDays;
    svc.get.mockReturnValue(of(withoutField));
    create();
    expect(hideRow()).toContain('After 14 days');
    fixture.destroy();
    TestBed.resetTestingModule();

    svc.get.mockReturnValue(of({ ...company, boardHideClosedAfterDays: null }));
    create();
    expect(hideRow()).toContain('Never hidden');
  });

  it('saves a changed auto-hide day count', () => {
    svc.update.mockReturnValue(of(company));
    const c = create();
    c.form.patchValue({ boardHideClosedAfterDays: 60 });
    c.save();
    expect(svc.update).toHaveBeenCalledWith({ ...company, boardHideClosedAfterDays: 60 });
  });

  it('sends the board card colour mode and pills back unchanged when the profile is saved (PUT replaces every field)', () => {
    const withBoard = {
      ...company,
      boardCardColorMode: BoardCardColorModeConstants.Rules,
      boardCardPills: [BoardCardPillConstants.Tags, BoardCardPillConstants.Shift],
    };
    svc.get.mockReturnValue(of(withBoard));
    svc.update.mockReturnValue(of(withBoard));
    const c = create();
    c.form.patchValue({ name: 'Acme 2' });
    c.save();
    const sent = svc.update.mock.calls[0][0] as Company;
    expect(sent.boardCardColorMode).toBe(BoardCardColorModeConstants.Rules);
    expect(sent.boardCardPills).toEqual([BoardCardPillConstants.Tags, BoardCardPillConstants.Shift]);
  });

  it('adopts what the board settings saved, so a later profile save does not send the old values', () => {
    svc.update.mockReturnValue(of(company));
    const c = create();
    c.onBoardSettingsSaved({
      ...company,
      boardCardColorMode: BoardCardColorModeConstants.Source,
      boardCardPills: [BoardCardPillConstants.Offer],
    });
    c.save();
    const sent = svc.update.mock.calls[0][0] as Company;
    expect(sent.boardCardColorMode).toBe(BoardCardColorModeConstants.Source);
    expect(sent.boardCardPills).toEqual([BoardCardPillConstants.Offer]);
  });

  it('renders the board card settings once the company has loaded', () => {
    create();
    expect((fixture.nativeElement as HTMLElement).querySelector('app-board-settings')).not.toBeNull();
  });

  it('saves "never hide" as an explicit null and loads a null back as the checkbox', () => {
    svc.update.mockReturnValue(of(company));
    const c = create();
    c.form.patchValue({ boardNeverHide: true });
    c.save();
    const sent = svc.update.mock.calls[0][0] as Company;
    expect(sent.boardHideClosedAfterDays).toBeNull();
    expect('boardNeverHide' in sent).toBe(false);
    fixture.destroy();
    TestBed.resetTestingModule();

    svc.get.mockReturnValue(of({ ...company, boardHideClosedAfterDays: null }));
    const loaded = create();
    expect(loaded.form.getRawValue().boardNeverHide).toBe(true);
  });

  it('summarises, saves and loads the local radius (Chunk 68a): a number, off as null, and an omitted value as off', () => {
    svc.update.mockReturnValue(of(company));
    const c = create();
    expect(c.localRadiusSummary()).toBe('50 miles');
    c.form.patchValue({ localRadiusMiles: 75 });
    c.save();
    let sent = svc.update.mock.calls[0][0] as Company;
    expect(sent.localRadiusMiles).toBe(75);
    expect('localRadiusOff' in sent).toBe(false);

    c.startEdit();
    c.form.patchValue({ localRadiusOff: true });
    c.save();
    sent = svc.update.mock.calls[1][0] as Company;
    expect(sent.localRadiusMiles).toBeNull();
    expect(c.localRadiusSummary()).toBe('Off');
    fixture.destroy();
    TestBed.resetTestingModule();

    svc.get.mockReturnValue(of({ ...company, localRadiusMiles: null }));
    const loaded = create();
    expect(loaded.form.getRawValue().localRadiusOff).toBe(true);
    expect(loaded.form.controls.localRadiusMiles.disabled).toBe(true);
  });

  it('sends the current local radius back unchanged when something else is saved', () => {
    svc.update.mockReturnValue(of(company));
    const c = create();
    c.form.patchValue({ name: 'Acme 2' });
    c.save();
    expect((svc.update.mock.calls[0][0] as Company).localRadiusMiles).toBe(50);
  });

  it.each([0, 501, -1])('rejects a local radius of %s miles', (miles) => {
    svc.update.mockReturnValue(of(company));
    const c = create();
    c.form.patchValue({ localRadiusMiles: miles });
    c.save();
    expect(svc.update).not.toHaveBeenCalled();
  });

  it('shows the Local radius field with its helper text and no mention of tax', () => {
    const c = create();
    c.startEdit();
    fixture.detectChanges();
    const text = (fixture.nativeElement as HTMLElement).textContent ?? '';
    expect(text).toContain('Local radius (miles)');
    expect(text).toContain('within this distance of a facility');
    expect(text.toLowerCase()).not.toContain('tax');
  });

  it.each([0, 366, -1])('rejects an auto-hide of %s days', (days) => {
    svc.update.mockReturnValue(of(company));
    const c = create();
    c.form.patchValue({ boardHideClosedAfterDays: days });
    c.save();
    expect(svc.update).not.toHaveBeenCalled();
    expect(c.form.controls.boardHideClosedAfterDays.touched).toBe(true);
  });

  it('saves the feedback reminder settings', () => {
    svc.update.mockReturnValue(of(company));
    const c = create();
    c.form.patchValue({ feedbackRemindersEnabled: false, feedbackReminderAfterHours: 12 });
    c.save();
    expect(svc.update).toHaveBeenCalledWith({ ...company, feedbackRemindersEnabled: false, feedbackReminderAfterHours: 12 });
  });

  it.each([0, 169, -3])('rejects a feedback reminder delay of %s hours', (hours) => {
    const c = create();
    c.form.patchValue({ feedbackReminderAfterHours: hours });
    c.save();
    expect(svc.update).not.toHaveBeenCalled();
    expect(c.form.controls.feedbackReminderAfterHours.touched).toBe(true);
  });

  it('rejects an empty feedback reminder delay', () => {
    const c = create();
    c.form.patchValue({ feedbackReminderAfterHours: null as unknown as number });
    c.save();
    expect(svc.update).not.toHaveBeenCalled();
  });

  it('saves the submittal reply window', () => {
    svc.update.mockReturnValue(of(company));
    const c = create();
    c.form.patchValue({ submittalFeedbackHours: 72 });
    c.save();
    expect(svc.update).toHaveBeenCalledWith({ ...company, submittalFeedbackHours: 72 });
  });

  it.each([0, 721, -1])('rejects a submittal reply window of %s hours', (hours) => {
    const c = create();
    c.form.patchValue({ submittalFeedbackHours: hours });
    c.save();
    expect(svc.update).not.toHaveBeenCalled();
    expect(c.form.controls.submittalFeedbackHours.touched).toBe(true);
  });

  it('saves the ownership window and the duplicate block', () => {
    svc.update.mockReturnValue(of(company));
    const c = create();
    c.form.patchValue({ submittalOwnershipDays: 30, blockDuplicateSubmittals: true });
    c.save();
    expect(svc.update).toHaveBeenCalledWith({ ...company, submittalOwnershipDays: 30, blockDuplicateSubmittals: true });
  });

  it.each([0, 366, -1])('rejects an ownership window of %s days', (days) => {
    const c = create();
    c.form.patchValue({ submittalOwnershipDays: days });
    c.save();
    expect(svc.update).not.toHaveBeenCalled();
    expect(c.form.controls.submittalOwnershipDays.touched).toBe(true);
  });

  it('lists the duplicate block among the toggles, in plain words', () => {
    const c = create();
    const toggle = c.toggles.find((t) => t.key === 'blockDuplicateSubmittals');
    expect(toggle?.label).toContain('already sent them');
  });

  it('lists the wallboard names switch among the toggles, off by default, and saves it', () => {
    svc.update.mockReturnValue(of(company));
    const c = create();
    const toggle = c.toggles.find((t) => t.key === 'wallboardShowsNames');
    expect(toggle?.label).toContain('TV wallboard');
    expect(c.form.controls.wallboardShowsNames.value).toBe(false);
    c.form.patchValue({ wallboardShowsNames: true });
    c.save();
    expect(svc.update).toHaveBeenCalledWith({ ...company, wallboardShowsNames: true });
  });

  it('lists the HCSS measure IDs switch among the toggles, off by default, and saves it', () => {
    svc.update.mockReturnValue(of(company));
    const c = create();
    const toggle = c.toggles.find((t) => t.key === 'showHcssMeasureIds');
    expect(toggle?.label).toBe('Show Joint Commission measure IDs (HCSS-6/7)');
    expect(c.form.controls.showHcssMeasureIds.value).toBe(false);
    c.form.patchValue({ showHcssMeasureIds: true });
    c.save();
    expect(svc.update).toHaveBeenCalledWith({ ...company, showHcssMeasureIds: true });
  });

  it('save failure clears saving and toasts an error', () => {
    svc.update.mockReturnValue(throwError(() => ({ status: 500 })));
    const c = create();
    c.save();
    expect(c.saving()).toBe(false);
    expect(c.saved()).toBe(false);
    expect(toast.error).toHaveBeenCalledWith("Couldn't save company profile. Please try again.");
  });

  it('a new save resets the saved flag while in flight', () => {
    svc.update.mockReturnValueOnce(of(company));
    const c = create();
    c.save();
    expect(c.saved()).toBe(true);
    svc.update.mockReturnValueOnce(throwError(() => ({ status: 500 })));
    c.save();
    expect(c.saved()).toBe(false);
  });

  it('ignores a second save while one is in flight', () => {
    svc.update.mockReturnValue(NEVER);
    const c = create();
    c.save();
    c.save();
    expect(svc.update).toHaveBeenCalledTimes(1);
    expect(c.saving()).toBe(true);
  });

  it('shows skeleton placeholders while loading instead of the empty state', () => {
    svc.get.mockReturnValue(NEVER);
    create();
    const el: HTMLElement = fixture.nativeElement;
    expect(el.querySelector('app-skeleton')).not.toBeNull();
    expect(el.querySelector('[aria-busy="true"]')).not.toBeNull();
    expect(fixture.nativeElement.querySelector('form')).toBeNull();
  });

  it('ignores an invalid day count while "never hide" is ticked (the box is disabled)', () => {
    svc.update.mockReturnValue(of(company));
    const c = create();
    c.form.patchValue({ boardHideClosedAfterDays: 0 });
    c.form.controls.boardNeverHide.setValue(true);
    expect(c.form.controls.boardHideClosedAfterDays.disabled).toBe(true);
    c.save();
    expect(svc.update).toHaveBeenCalledTimes(1);
    expect((svc.update.mock.calls[0][0] as Company).boardHideClosedAfterDays).toBeNull();
    c.form.controls.boardNeverHide.setValue(false);
    expect(c.form.controls.boardHideClosedAfterDays.enabled).toBe(true);
  });
});
