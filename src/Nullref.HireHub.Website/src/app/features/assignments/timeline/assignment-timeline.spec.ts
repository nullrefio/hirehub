import { signal } from '@angular/core';
import { HelpPreferencesService } from '../../../shared/tours/help-preferences.service';
import { HttpErrorResponse } from '@angular/common/http';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { By } from '@angular/platform-browser';
import { Router, provideRouter } from '@angular/router';
import { of, throwError } from 'rxjs';
import { AssignmentCancelledByConstants } from '../../../api/models/assignment-cancelled-by-constants';
import { AssignmentStatusConstants } from '../../../api/models/assignment-status-constants';
import { MarginBandConstants } from '../../../api/models/margin-band-constants';
import { Permission } from '../../../core/auth/auth.models';
import { AuthService } from '../../../core/auth/auth.service';
import { ToastService } from '../../../shared/notifications/toast.service';
import { AssignmentService } from '../assignment.service';
import { ExtendAssignmentDialogComponent } from '../extend-assignment-dialog';
import { AssignmentTimelineComponent } from './assignment-timeline';
import { makeBar, makeRow, makeStory, makeTimeline } from './timeline-fixtures';

describe('AssignmentTimelineComponent', () => {
  let fixture: ComponentFixture<AssignmentTimelineComponent>;
  let timeline: ReturnType<typeof vi.fn>;
  let extend: ReturnType<typeof vi.fn>;
  let navigate: ReturnType<typeof vi.spyOn>;

  function create(opts: { canEdit?: boolean; result?: unknown } = {}) {
    timeline = vi.fn(() => opts.result ?? of(makeStory()));
    extend = vi.fn();
    TestBed.configureTestingModule({
      imports: [AssignmentTimelineComponent],
      providers: [
        { provide: HelpPreferencesService, useValue: { hintsEnabled: signal(true) } },
        provideRouter([]),
        { provide: AssignmentService, useValue: { timeline, extend } },
        { provide: ToastService, useValue: { success: vi.fn(), error: vi.fn() } },
        { provide: AuthService, useValue: { hasPermission: (p: Permission) => (opts.canEdit ?? true) && p === Permission.EditCandidates } },
      ],
    });
    navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    fixture = TestBed.createComponent(AssignmentTimelineComponent);
    fixture.detectChanges();
    return fixture.componentInstance;
  }

  const el = () => fixture.nativeElement as HTMLElement;
  const bar = (id: string) => el().querySelector(`[data-testid="tl-bar-${id}"]`) as SVGGElement;
  const names = () => Array.from(el().querySelectorAll('[data-testid="tl-name"]')).map((n) => n.textContent?.trim());
  const key = (target: Element, k: string) => {
    target.dispatchEvent(new KeyboardEvent('keydown', { key: k, bubbles: true, cancelable: true }));
    fixture.detectChanges();
  };
  const pointer = (target: Element, type: string, clientX: number) => {
    target.dispatchEvent(new MouseEvent(type, { clientX, bubbles: true, cancelable: true }));
    fixture.detectChanges();
  };
  const dialog = () => fixture.debugElement.query(By.directive(ExtendAssignmentDialogComponent));

  it('asks for the window, shows the one-sentence summary and one name per clinician', () => {
    create();

    expect(timeline).toHaveBeenCalledWith(expect.objectContaining({ from: expect.stringMatching(/^\d{4}-\d{2}-\d{2}$/), to: expect.stringMatching(/^\d{4}-\d{2}-\d{2}$/), facility: null, recruiterUserId: null }));
    expect(el().querySelector('[data-testid="tl-summary"]')?.textContent).toContain('4 assignments for 4 clinicians');
    expect(names()).toEqual(['Ada Nurse', 'Bea Cole', 'Cy Dunn', 'Dee Ellis']);
    expect(el().querySelectorAll('[data-testid^="tl-bar-"]').length).toBe(4);
  });

  it('draws the today line, the extension tail and the dashed plan of an assignment ended early', () => {
    create();

    expect(el().querySelector('[data-testid="tl-today"]')).not.toBeNull();
    expect(bar('ada1').querySelector('[data-testid="tl-tail"]')).not.toBeNull();
    expect(bar('bea1').querySelector('[data-testid="tl-tail"]')).toBeNull();
    expect(bar('cy1').querySelector('[data-testid="tl-planned"]')).not.toBeNull();
  });

  it('puts a red diamond with its sentence where a credential expires inside a bar, and a triangle for a job start', () => {
    create();

    const diamond = bar('ada1').querySelector('[data-testid="tl-diamond"]');
    expect(diamond?.textContent).toContain('BLS expires 20 Nov — 6 weeks before end');
    expect(bar('ada1').getAttribute('aria-label')).toContain('BLS expires 20 Nov — 6 weeks before end');
    expect(bar('bea1').querySelectorAll('[data-testid="tl-diamond"]').length).toBe(1);
    expect(bar('bea1').querySelector('[data-testid="tl-job-start"]')?.textContent).toContain('Job start 26 Oct');
  });

  it('never says colour alone: every bar has a label with words and the key names the statuses', () => {
    create();

    for (const b of Array.from(el().querySelectorAll('[data-testid^="tl-bar-"]'))) expect(b.getAttribute('aria-label')).toMatch(/Scheduled|Active|Ended early|Completed/);
    const legend = el().querySelector('[data-testid="tl-legend"]')?.textContent ?? '';
    for (const word of ['Cedar Grove', 'Mercy General', 'Scheduled', 'Active', 'Ended early', 'Credential expires inside the assignment', 'Lighter tail']) expect(legend).toContain(word);
  });

  it('offers colour by margin band only when the server sent bands, and then names the band on each bar (Chunk 62a)', () => {
    create();
    const options = () => Array.from(el().querySelectorAll('[data-testid="tl-colour"] option')).map((o) => (o as HTMLOptionElement).value);
    expect(options()).toEqual(['facility', 'status']);
    expect(el().querySelector('[data-testid="tl-table-margin"]')).toBeNull();
    TestBed.resetTestingModule();

    const story = makeStory();
    story.rows[0].bars[0].marginBand = MarginBandConstants.Thin;
    const c = create({ result: of(story) });
    expect(options()).toEqual(['facility', 'status', 'margin']);

    c.colour.set('margin');
    fixture.detectChanges();

    expect(bar(story.rows[0].bars[0].assignmentId).getAttribute('aria-label')).toContain('Thin margin');
    expect(el().querySelector('[data-testid="tl-legend"]')?.textContent).toContain('Thin margin');
  });

  it('draws a cancelled bar hollow, and "Show cancelled" (on by default) hides it client-side (Chunk 67a)', () => {
    const story = makeStory();
    story.rows.push(
      makeRow({
        candidateId: 'fay',
        name: 'Fay Gold',
        bars: [makeBar({ assignmentId: 'fay1', ticketId: 'tFay', status: AssignmentStatusConstants.Cancelled, canExtend: false, cancelledBy: AssignmentCancelledByConstants.Clinician, cancellationReasonName: 'Found another job' })],
      }),
    );
    create({ result: of(story) });

    const box = () => el().querySelector('[data-testid="tl-show-cancelled"]') as HTMLInputElement;
    expect(box().checked).toBe(true);
    expect(bar('fay1').querySelector('[data-hollow="true"]')).not.toBeNull();
    expect(bar('fay1').getAttribute('aria-label')).toContain('cancelled before start · Clinician · Found another job');
    expect(el().querySelector('[data-testid="tl-legend"]')?.textContent).toContain('Cancelled');

    box().click();
    fixture.detectChanges();

    expect(bar('fay1')).toBeNull();
    expect(names()).not.toContain('Fay Gold');
    expect(timeline).toHaveBeenCalledTimes(1);
  });

  it('shows the details of a focused bar, including its markers, in the tooltip', () => {
    create();

    bar('ada1').dispatchEvent(new Event('focus'));
    fixture.detectChanges();

    const tip = el().querySelector('[data-testid="tl-tip"]')?.textContent ?? '';
    expect(tip).toContain('Ada Nurse');
    expect(tip).toContain('BLS expires 20 Nov — 6 weeks before end');
    expect(tip).toContain('Extended once');
  });

  it('switches zoom, which changes the width of the drawing', () => {
    create();
    const width = () => Number(el().querySelector('[data-testid="tl-svg"]')?.getAttribute('width'));
    const monthWidth = width();

    (el().querySelector('[data-testid="tl-zoom-quarter"]') as HTMLButtonElement).click();
    fixture.detectChanges();

    expect(width()).toBeLessThan(monthWidth);
    expect(el().querySelector('[data-testid="tl-zoom-quarter"]')?.getAttribute('aria-pressed')).toBe('true');
    expect(timeline).toHaveBeenCalledTimes(1);
  });

  it('groups into swimlanes by facility and by recruiter without asking the server again', () => {
    const c = create();

    c.group.set('facility');
    fixture.detectChanges();
    expect(Array.from(el().querySelectorAll('[data-testid="tl-lane"]')).map((n) => n.textContent?.replace(/\s+/g, ' ').trim())).toEqual(['Cedar Grove (3)', 'Mercy General (1)']);

    c.group.set('recruiter');
    fixture.detectChanges();
    expect(el().querySelectorAll('[data-testid="tl-lane"]').length).toBe(3);
    expect(timeline).toHaveBeenCalledTimes(1);
  });

  it('asks the server again for a facility or a recruiter, and for another window', () => {
    const c = create();

    c.onFacilityChange('Mercy General');
    expect(timeline).toHaveBeenLastCalledWith(expect.objectContaining({ facility: 'Mercy General' }));
    c.onRecruiterChange('u1');
    expect(timeline).toHaveBeenLastCalledWith(expect.objectContaining({ facility: 'Mercy General', recruiterUserId: 'u1' }));
    c.onMonthsChange(18);
    expect(timeline).toHaveBeenCalledTimes(4);
  });

  it('toggles to a table with one line per assignment, in words, and back', () => {
    create();

    (el().querySelector('[data-testid="tl-view-table"]') as HTMLButtonElement).click();
    fixture.detectChanges();

    expect(el().querySelector('[data-testid="tl-svg"]')).toBeNull();
    const rows = Array.from(el().querySelectorAll('[data-testid="tl-table-row"]'));
    expect(rows).toHaveLength(4);
    expect(rows[0].textContent).toContain('Ada Nurse');
    expect(rows[0].textContent).toContain('Extended once, original end 21 Dec');
    expect(rows[0].textContent).toContain('BLS expires 20 Nov — 6 weeks before end');
    expect(rows[2].textContent).toContain('Planned end was 22 Nov');

    (el().querySelector('[data-testid="tl-view-chart"]') as HTMLButtonElement).click();
    fixture.detectChanges();
    expect(el().querySelector('[data-testid="tl-svg"]')).not.toBeNull();
  });

  it('explains an empty window instead of drawing nothing', () => {
    create({ result: of(makeTimeline({ rows: [], facilities: [] })) });

    expect(el().querySelector('[data-testid="tl-empty"]')?.textContent).toContain('No assignments in this window');
    expect(el().querySelector('[data-testid="tl-svg"]')).toBeNull();
    expect(el().querySelector('[data-testid="tl-summary"]')?.textContent).toMatch(/^No assignments between/);
  });

  it('says so when the answer was cut or the diamonds may be incomplete', () => {
    create({ result: of(makeTimeline({ truncated: true, markersMayBeIncomplete: true })) });

    expect(el().querySelector('[data-testid="tl-truncated"]')).not.toBeNull();
    expect(el().querySelector('[data-testid="tl-horizon"]')?.textContent).toContain('may be incomplete');
  });

  it('shows the server message when the window is refused, with a way to try again', () => {
    create({ result: throwError(() => new HttpErrorResponse({ status: 422, error: { message: 'The window can be at most 18 months long.' } })) });

    expect(el().querySelector('[data-testid="tl-error"]')?.textContent).toBeTruthy();
    expect(el().querySelector('[data-testid="tl-svg"]')).toBeNull();
  });

  // ---- keyboard

  it('has a single tab stop and moves between bars with the arrow keys', () => {
    const c = create();
    const tabbable = () => Array.from(el().querySelectorAll('[data-testid^="tl-bar-"]')).filter((b) => b.getAttribute('tabindex') === '0').map((b) => b.getAttribute('data-bar-key'));
    expect(tabbable()).toHaveLength(1);

    const first = tabbable()[0]!;
    key(bar(first), 'ArrowDown');
    expect(c.focusedKey()).not.toBe(first);
    expect(tabbable()).toEqual([c.focusedKey()]);

    key(bar(c.focusedKey()!), 'ArrowUp');
    expect(c.focusedKey()).toBe(first);
  });

  it('opens the ticket with Enter and on click', () => {
    create();

    key(bar('bea1'), 'Enter');
    expect(navigate).toHaveBeenCalledWith(['/tickets', 'tBea']);

    bar('cy1').dispatchEvent(new Event('click'));
    expect(navigate).toHaveBeenCalledWith(['/tickets', 'tCy']);
  });

  it('opens the extend dialog from the keyboard with E, but only for someone who can edit and a bar that can be extended', () => {
    create();
    key(bar('cy1'), 'e');
    expect(dialog()).toBeNull();

    key(bar('ada1'), 'e');
    expect(dialog()).not.toBeNull();
    expect(dialog().componentInstance.assignment).toEqual({ ticketId: 'tAda', candidateName: 'Ada Nurse', jobTitle: 'ICU RN nights', endDate: '2027-01-04' });
    expect(dialog().componentInstance.proposedEndDate).toBeNull();
  });

  it('does not offer the extend key or the drag handle without EditCandidates', () => {
    create({ canEdit: false });

    expect(el().querySelector('[data-testid="tl-handle-ada1"]')).toBeNull();
    key(bar('ada1'), 'e');
    expect(dialog()).toBeNull();
  });

  // ---- the one drag: extend by dragging the end of a bar

  it('gives the drag handle only to bars that can be extended', () => {
    create();

    expect(el().querySelector('[data-testid="tl-handle-ada1"]')).not.toBeNull();
    expect(el().querySelector('[data-testid="tl-handle-cy1"]')).toBeNull();
  });

  it('opens the extend dialog pre-filled with the dragged-to date on drop, and saves nothing', () => {
    create();
    const handle = el().querySelector('[data-testid="tl-handle-ada1"]')!;

    pointer(handle, 'pointerdown', 100);
    pointer(handle, 'pointermove', 140);
    expect(el().querySelector('[data-testid="tl-ghost"]')).not.toBeNull();
    pointer(handle, 'pointermove', 180);
    pointer(handle, 'pointerup', 180);

    // 80 px at 8 px a day: ten days after 4 Jan.
    expect(dialog()).not.toBeNull();
    expect(dialog().componentInstance.proposedEndDate).toBe('2027-01-14');
    expect(dialog().componentInstance.form.controls.newEndDate.value).toBe('2027-01-14');
    expect(extend).not.toHaveBeenCalled();
    expect(el().querySelector('[data-testid="tl-ghost"]')).toBeNull();
  });

  it('opens nothing for a click on the handle or a drag backwards', () => {
    create();
    const handle = el().querySelector('[data-testid="tl-handle-ada1"]')!;

    pointer(handle, 'pointerdown', 100);
    pointer(handle, 'pointerup', 100);
    pointer(handle, 'pointerdown', 100);
    pointer(handle, 'pointermove', 40);
    pointer(handle, 'pointerup', 40);

    expect(dialog()).toBeNull();
    expect(extend).not.toHaveBeenCalled();
  });

  it('drops the drag when it is cancelled', () => {
    const c = create();
    const handle = el().querySelector('[data-testid="tl-handle-ada1"]')!;

    pointer(handle, 'pointerdown', 100);
    pointer(handle, 'pointermove', 180);
    pointer(handle, 'pointercancel', 180);

    expect(c.drag()).toBeNull();
    expect(dialog()).toBeNull();
  });

  it('reloads the timeline once the extension is saved in the dialog', () => {
    const c = create();
    key(bar('ada1'), 'e');
    expect(timeline).toHaveBeenCalledTimes(1);

    c.onExtended();
    fixture.detectChanges();

    expect(timeline).toHaveBeenCalledTimes(2);
    expect(dialog()).toBeNull();
  });

  it('shows no money anywhere on the page', () => {
    create();

    expect(el().textContent).not.toMatch(/\$|pay rate|bill rate|margin/i);
  });
});
