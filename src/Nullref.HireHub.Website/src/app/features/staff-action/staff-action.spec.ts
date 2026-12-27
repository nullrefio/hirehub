import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, Router, convertToParamMap, provideRouter } from '@angular/router';
import { Observable, of } from 'rxjs';
import { StaffActionDecisionConstants } from '../../api/models/staff-action-decision-constants';
import { StaffActionPurposeConstants } from '../../api/models/staff-action-purpose-constants';
import { StaffActionResultModel } from '../../api/models/staff-action-result-model';
import { StaffActionStateConstants } from '../../api/models/staff-action-state-constants';
import { StaffActionSummaryModel } from '../../api/models/staff-action-summary-model';
import { PublicStaffActionService } from '../../api/services/public-staff-action.service';
import { StaffActionComponent } from './staff-action';

describe('StaffActionComponent', () => {
  const resolve = vi.fn<(p: unknown) => Observable<StaffActionSummaryModel>>();
  const execute = vi.fn<(p: unknown) => Observable<StaffActionResultModel>>();
  let navigate: ReturnType<typeof vi.spyOn>;

  const offer: StaffActionSummaryModel = {
    state: StaffActionStateConstants.Valid,
    purpose: StaffActionPurposeConstants.OfferDecision,
    allowedDecisions: [StaffActionDecisionConstants.Approve, StaffActionDecisionConstants.Reject],
    actingAsName: 'Hana Manager',
    candidateName: 'Ada Lovelace',
    jobTitle: 'Engineer',
    compensationHidden: true,
    ticketId: 't1',
  };

  function create(fragment: string | null) {
    TestBed.configureTestingModule({
      imports: [StaffActionComponent],
      providers: [
        provideRouter([]),
        {
          provide: ActivatedRoute,
          useValue: {
            snapshot: { paramMap: convertToParamMap({ tenantSlug: 'acme' }), fragment },
          },
        },
        {
          provide: PublicStaffActionService,
          useValue: {
            apiV1PublicTenantSlugStaffActionsResolvePost: resolve,
            apiV1PublicTenantSlugStaffActionsExecutePost: execute,
          },
        },
      ],
    });
    navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    const fixture = TestBed.createComponent(StaffActionComponent);
    fixture.detectChanges();
    return fixture;
  }

  const el = (f: { nativeElement: unknown }) => f.nativeElement as HTMLElement;
  const buttons = (f: { nativeElement: unknown }) =>
    Array.from(el(f).querySelectorAll('button')) as HTMLButtonElement[];
  const byText = (f: { nativeElement: unknown }, text: string) =>
    buttons(f).find((b) => b.textContent?.includes(text));

  beforeEach(() => {
    resolve.mockReset();
    execute.mockReset();
  });

  it('strips the fragment, resolves read-only and never executes before a click', () => {
    resolve.mockReturnValue(of(offer));
    const fixture = create('token=abc123&decision=Approve');
    expect(navigate).toHaveBeenCalledWith(
      [],
      expect.objectContaining({ fragment: undefined, replaceUrl: true }),
    );
    expect(resolve).toHaveBeenCalledWith({ tenantSlug: 'acme', body: { token: 'abc123' } });
    expect(execute).not.toHaveBeenCalled();
    expect(el(fixture).textContent).toContain('Ada Lovelace');
    expect(el(fixture).textContent).toContain('Hidden for your role');
    expect(el(fixture).textContent).not.toContain('abc123');
  });

  it('shows the invalid state without calling the API when there is no token', () => {
    const fixture = create(null);
    expect(resolve).not.toHaveBeenCalled();
    expect(el(fixture).textContent).toContain('not valid');
  });

  it('approves on click, guards a double click and shows the outcome', () => {
    resolve.mockReturnValue(of(offer));
    execute.mockReturnValue(
      of({
        succeeded: true,
        state: StaffActionStateConstants.Used,
        outcome: 'Offer approved.',
        ticketId: 't1',
      }),
    );
    const fixture = create('token=abc123');
    byText(fixture, 'Approve offer')!.click();
    fixture.detectChanges();
    expect(execute).toHaveBeenCalledTimes(1);
    expect(execute).toHaveBeenCalledWith({
      tenantSlug: 'acme',
      body: { token: 'abc123', decision: StaffActionDecisionConstants.Approve, comment: null },
    });
    expect(el(fixture).textContent).toContain('Offer approved.');
    expect(el(fixture).querySelector('a')?.textContent).toContain('Open in HireHub');
    expect(buttons(fixture).length).toBe(0);
  });

  it('reject asks for confirmation and sends the optional reason', () => {
    resolve.mockReturnValue(of(offer));
    execute.mockReturnValue(
      of({ succeeded: true, state: StaffActionStateConstants.Used, outcome: 'Rejected.' }),
    );
    const fixture = create('token=abc123');
    byText(fixture, 'Reject offer')!.click();
    fixture.detectChanges();
    expect(execute).not.toHaveBeenCalled();
    const area = el(fixture).querySelector('textarea')!;
    area.value = ' too high ';
    area.dispatchEvent(new Event('input'));
    byText(fixture, 'Confirm reject')!.click();
    expect(execute).toHaveBeenCalledWith({
      tenantSlug: 'acme',
      body: { token: 'abc123', decision: StaffActionDecisionConstants.Reject, comment: 'too high' },
    });
  });

  it('offers only the allowed decision for an advance link', () => {
    resolve.mockReturnValue(
      of({
        state: StaffActionStateConstants.Valid,
        purpose: StaffActionPurposeConstants.TicketAdvance,
        allowedDecisions: [StaffActionDecisionConstants.Advance],
        candidateName: 'Ada',
        jobTitle: 'Engineer',
        currentStageName: 'Screen',
        nextStageName: 'Interview',
        compensationHidden: false,
      }),
    );
    const fixture = create('token=abc123');
    expect(byText(fixture, 'Advance to Interview')).toBeTruthy();
    expect(byText(fixture, 'Reject')).toBeUndefined();
  });

  it('shows a friendly message for a used link', () => {
    resolve.mockReturnValue(
      of({ state: StaffActionStateConstants.Used, allowedDecisions: [], compensationHidden: false }),
    );
    const fixture = create('token=abc123');
    expect(el(fixture).textContent).toContain('already used');
  });
});
