import { signal } from '@angular/core';
import { HelpPreferencesService } from '../../../shared/tours/help-preferences.service';
import { HttpErrorResponse } from '@angular/common/http';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { By } from '@angular/platform-browser';
import { provideRouter } from '@angular/router';
import { of, throwError } from 'rxjs';
import { RedeployOutcomeConstants } from '../../../api/models/redeploy-outcome-constants';
import { Permission } from '../../../core/auth/auth.models';
import { AuthService } from '../../../core/auth/auth.service';
import { ToastService } from '../../../shared/notifications/toast.service';
import { AssignmentService } from '../assignment.service';
import { ExtendAssignmentDialogComponent } from '../extend-assignment-dialog';
import { makeItem, makeMatch, makeOutcome, makeQueue } from './ending-soon-fixtures';
import { EndingSoonComponent } from './ending-soon';

describe('EndingSoonComponent', () => {
  let fixture: ComponentFixture<EndingSoonComponent>;
  let endingSoon: ReturnType<typeof vi.fn>;
  let redeploy: ReturnType<typeof vi.fn>;
  let recordOutcome: ReturnType<typeof vi.fn>;
  let toast: { success: ReturnType<typeof vi.fn>; error: ReturnType<typeof vi.fn> };

  function create(opts: { canEdit?: boolean; result?: unknown } = {}) {
    endingSoon = vi.fn(() => opts.result ?? of(makeQueue()));
    redeploy = vi.fn(() => of({ ticketId: 'new-ticket', jobId: 'j1', jobTitle: 'ICU RN days', created: true }));
    recordOutcome = vi.fn((_id: string, body: { outcome: RedeployOutcomeConstants; note?: string | null }) => of(makeOutcome({ outcome: body.outcome, note: body.note ?? null })));
    toast = { success: vi.fn(), error: vi.fn() };
    TestBed.configureTestingModule({
      imports: [EndingSoonComponent],
      providers: [
        { provide: HelpPreferencesService, useValue: { hintsEnabled: signal(true) } },
        provideRouter([]),
        { provide: AssignmentService, useValue: { endingSoon, redeploy, recordOutcome, extend: vi.fn() } },
        { provide: ToastService, useValue: toast },
        { provide: AuthService, useValue: { hasPermission: (p: Permission) => (opts.canEdit ?? true) && p === Permission.EditCandidates } },
      ],
    });
    fixture = TestBed.createComponent(EndingSoonComponent);
    fixture.detectChanges();
    return fixture.componentInstance;
  }

  const el = () => fixture.nativeElement as HTMLElement;
  const q = <T extends Element = HTMLElement>(id: string) => el().querySelector(`[data-testid="${id}"]`) as T | null;
  const click = (target: Element | null) => {
    (target as HTMLElement).click();
    fixture.detectChanges();
  };

  it('asks for 28 days by default and lists each ending assignment with its days left and the top jobs with their reasons', () => {
    create();

    expect(endingSoon).toHaveBeenCalledWith(28, null);
    expect(q('es-summary')?.textContent).toContain('2 assignments end in the next 28 days');
    const first = q('es-item-a1')!;
    expect(first.textContent).toContain('Ada Nurse');
    expect(first.textContent).toContain('Ends 2026-10-26');
    expect(first.querySelector('[data-testid="es-days-left"]')?.textContent).toContain('21 days left');
    expect(first.querySelectorAll('[data-testid^="es-match-"]').length).toBe(2);
    expect(first.querySelector('[data-testid="es-reasons"]')?.textContent?.trim()).toBe('ICU • TX licence • Starts 3 days after the end date');
  });

  it('prints the Do Not Return notes under the matches, and with no matches at all', () => {
    create({ result: of(makeQueue({ items: [makeItem({ doNotReturnNotes: ["Not matched at St. Mary's: Do Not Return"] }), makeItem({ assignmentId: 'a2', matches: [], doNotReturnNotes: ['Not matched at Oak: Do Not Return'] }), makeItem({ assignmentId: 'a3' })] })) });
    const notes = Array.from(el().querySelectorAll('[data-testid="es-dnr-note"]')).map((n) => n.textContent?.trim());
    expect(notes).toEqual(["Not matched at St. Mary's: Do Not Return", 'Not matched at Oak: Do Not Return']);
  });

  it('says the urgency in words and not by colour alone', () => {
    create();

    const soon = q('es-item-a2')!;
    expect(soon.querySelector('[data-testid="es-days-left"]')?.textContent).toContain('5 days left');
    expect(soon.querySelector('[data-testid="es-days-left"]')?.textContent).toContain('This week');
    expect(soon.querySelector('[data-testid="es-no-matches"]')?.textContent).toContain('No open job fits yet');
  });

  it('links to the timeline and the ticket', () => {
    create();

    expect(q('es-timeline-link')?.getAttribute('href')).toBe('/assignments/timeline');
    expect(q('es-item-a1')!.querySelector('a[href="/tickets/t1"]')).not.toBeNull();
  });

  it('shows an empty state when nobody is ending', () => {
    create({ result: of(makeQueue({ items: [] })) });

    expect(q('es-empty')?.textContent).toContain('Nobody finishes in the next 28 days');
    expect(q('es-summary')?.textContent).toContain('No assignments end in the next 28 days.');
  });

  it('reloads with the chosen look-ahead', () => {
    const c = create();

    c.onDaysChange(60);

    expect(endingSoon).toHaveBeenLastCalledWith(60, null);
  });

  it('shows the error with a way to try again', () => {
    create({ result: throwError(() => new HttpErrorResponse({ status: 500 })) });

    expect(q('es-error')?.getAttribute('role')).toBe('alert');
    endingSoon.mockReturnValue(of(makeQueue()));
    click(q('es-error')!.querySelector('button'));
    expect(q('es-error')).toBeNull();
    expect(endingSoon).toHaveBeenCalledTimes(2);
  });

  it('adds to the pipeline in one click, names the person and job for screen readers, and then shows the ticket', () => {
    create();
    const button = q('es-add-j1')!;
    expect(button.getAttribute('aria-label')).toBe('Add Ada Nurse to the pipeline for ICU RN days at Oak Valley');

    click(button);

    expect(redeploy).toHaveBeenCalledWith('a1', 'j1');
    expect(toast.success).toHaveBeenCalledWith('Ada Nurse was added to the pipeline for ICU RN days.');
    expect(q('es-add-j1')).toBeNull();
    const inPipeline = q('es-match-j1')!.querySelector('[data-testid="es-in-pipeline"]');
    expect(inPipeline?.textContent).toContain('In pipeline');
    expect(inPipeline?.querySelector('a')?.getAttribute('href')).toBe('/tickets/new-ticket');
  });

  it('says so when the candidate was already in that pipeline, and shows the server message on a failure', () => {
    create();
    redeploy.mockReturnValueOnce(of({ ticketId: 'old', jobId: 'j1', jobTitle: 'ICU RN days', created: false }));
    click(q('es-add-j1'));
    expect(toast.success).toHaveBeenCalledWith('Ada Nurse is already in the pipeline for ICU RN days.');

    redeploy.mockReturnValueOnce(throwError(() => new HttpErrorResponse({ status: 422, error: { message: 'That job is closed.' } })));
    click(q('es-add-j2'));
    expect(toast.error).toHaveBeenCalledWith('That job is closed.');
    expect(q('es-add-j2')).not.toBeNull();
  });

  it('shows an existing pipeline entry instead of the button', () => {
    create({ result: of(makeQueue({ items: [makeItem({ matches: [makeMatch({ inPipeline: true, ticketId: 'tx' })] })] })) });

    expect(q('es-add-j1')).toBeNull();
    expect(q('es-in-pipeline')?.textContent).toContain('In pipeline');
  });

  it('has no add or outcome buttons without EditCandidates', () => {
    create({ canEdit: false });

    expect(q('es-add-j1')).toBeNull();
    expect(q('es-outcome-toggle-a1')).toBeNull();
    expect(q('es-match-j1')).not.toBeNull();
  });

  it('opens the outcome menu with the three choices, a note box and an aria-expanded toggle', () => {
    create();
    const toggle = q('es-outcome-toggle-a1')!;
    expect(toggle.getAttribute('aria-expanded')).toBe('false');
    expect(toggle.getAttribute('aria-label')).toBe('Log an outcome for Ada Nurse');

    click(toggle);

    expect(toggle.getAttribute('aria-expanded')).toBe('true');
    const form = q('es-outcome-form-a1')!;
    expect(Array.from(form.querySelectorAll('input[type="radio"]')).length).toBe(3);
    expect(form.textContent).toContain('Not interested');
    expect(form.textContent).toContain('Extending');
    expect(form.textContent).toContain('Placed elsewhere');
    expect(q('es-note')?.getAttribute('aria-label')).toBe('Outcome note');
  });

  it('asks for a choice before saving', () => {
    const c = create();
    click(q('es-outcome-toggle-a1'));

    c.saveOutcome(c.model()!.items[0]);
    fixture.detectChanges();

    expect(recordOutcome).not.toHaveBeenCalled();
    expect(q('es-outcome-error')?.textContent).toContain('Pick what came of it');
  });

  it('logs "not interested" with the note and shows it as the last outcome', () => {
    const c = create();
    click(q('es-outcome-toggle-a1'));
    click(q(`es-choice-${RedeployOutcomeConstants.NotInterested}`));
    c.outcomeNote.set('  Taking a break  ');

    c.saveOutcome(c.model()!.items[0]);
    fixture.detectChanges();

    expect(recordOutcome).toHaveBeenCalledWith('a1', { outcome: RedeployOutcomeConstants.NotInterested, note: 'Taking a break' });
    expect(q('es-outcome-form-a1')).toBeNull();
    expect(q('es-item-a1')!.querySelector('[data-testid="es-last-outcome"]')?.textContent).toContain('Not interested');
    expect(fixture.debugElement.query(By.directive(ExtendAssignmentDialogComponent))).toBeNull();
  });

  it('opens the existing extend dialog after logging "extending", and saves no extension itself', () => {
    const c = create();
    click(q('es-outcome-toggle-a1'));
    click(q(`es-choice-${RedeployOutcomeConstants.Extending}`));

    c.saveOutcome(c.model()!.items[0]);
    fixture.detectChanges();

    expect(recordOutcome).toHaveBeenCalledWith('a1', { outcome: RedeployOutcomeConstants.Extending, note: null });
    const dialog = fixture.debugElement.query(By.directive(ExtendAssignmentDialogComponent));
    expect(dialog).not.toBeNull();
    expect(dialog.componentInstance.assignment).toEqual({ ticketId: 't1', candidateName: 'Ada Nurse', jobTitle: 'ICU RN nights', endDate: '2026-10-26' });
  });

  it('reloads the queue once the extend dialog saves', () => {
    const c = create();
    c.extendTarget.set({ ticketId: 't1', candidateName: 'Ada Nurse', jobTitle: 'ICU RN nights', endDate: '2026-10-26' });

    c.onExtended();

    expect(c.extendTarget()).toBeNull();
    expect(endingSoon).toHaveBeenCalledTimes(2);
  });

  it('keeps the form open and shows the message when the outcome cannot be saved', () => {
    const c = create();
    click(q('es-outcome-toggle-a1'));
    click(q(`es-choice-${RedeployOutcomeConstants.PlacedElsewhere}`));
    recordOutcome.mockReturnValueOnce(throwError(() => new HttpErrorResponse({ status: 403, error: { message: 'Not allowed.' } })));

    c.saveOutcome(c.model()!.items[0]);
    fixture.detectChanges();

    expect(q('es-outcome-form-a1')).not.toBeNull();
    expect(q('es-outcome-error')?.textContent).toContain('Not allowed.');
  });

  it('refuses a note longer than 500 characters', () => {
    const c = create();
    click(q('es-outcome-toggle-a1'));
    click(q(`es-choice-${RedeployOutcomeConstants.NotInterested}`));
    c.outcomeNote.set('x'.repeat(501));

    c.saveOutcome(c.model()!.items[0]);
    fixture.detectChanges();

    expect(recordOutcome).not.toHaveBeenCalled();
    expect(q('es-outcome-error')?.textContent).toContain('500');
  });

  it('hides the ones with a logged outcome when asked, and explains an empty list', () => {
    create({ result: of(makeQueue({ items: [makeItem({ lastOutcome: makeOutcome() })] })) });
    expect(q('es-item-a1')).not.toBeNull();
    expect(q('es-last-outcome')?.textContent).toContain('Rae Recruiter');

    const box = q<HTMLInputElement>('es-hide-handled')!;
    box.checked = true;
    box.dispatchEvent(new Event('change'));
    fixture.detectChanges();

    expect(q('es-item-a1')).toBeNull();
    expect(q('es-empty')?.textContent).toContain('already has an outcome logged');
  });

  it('notes when there is no availability on file', () => {
    create({ result: of(makeQueue({ items: [makeItem({ usedAvailability: false })] })) });

    expect(q('es-no-availability')?.textContent).toContain('No availability on file');
  });

  it('never shows a pay or bill rate', () => {
    create();

    expect(el().textContent).not.toMatch(/\$\d|pay rate|bill rate|margin/i);
  });
});
