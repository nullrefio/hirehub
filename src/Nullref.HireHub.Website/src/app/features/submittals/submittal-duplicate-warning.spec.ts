import { TestBed } from '@angular/core/testing';
import { SubmittalDuplicateWarningComponent } from './submittal-duplicate-warning';
import { makeDuplicate, makeDuplicateCheck } from './submittal-fixtures';

describe('SubmittalDuplicateWarningComponent', () => {
  function render(check: ReturnType<typeof makeDuplicateCheck> | null, excludeThisTicket = false) {
    TestBed.resetTestingModule();
    TestBed.configureTestingModule({ imports: [SubmittalDuplicateWarningComponent] });
    const fixture = TestBed.createComponent(SubmittalDuplicateWarningComponent);
    fixture.componentRef.setInput('check', check);
    fixture.componentRef.setInput('excludeThisTicket', excludeThisTicket);
    fixture.detectChanges();
    return fixture;
  }

  const q = (f: { nativeElement: HTMLElement }, id: string) => f.nativeElement.querySelector(`[data-testid="${id}"]`) as HTMLElement | null;

  it('renders nothing without a check or without matches', () => {
    expect(q(render(null), 'duplicate-warning')).toBeNull();
    expect(q(render(makeDuplicateCheck()), 'duplicate-warning')).toBeNull();
  });

  it('lists every match as the server worded it, as a status for assistive tech, with the window', () => {
    const fixture = render(
      makeDuplicateCheck({
        ownershipDays: 60,
        items: [makeDuplicate(), makeDuplicate({ submittalId: 'd2', message: 'Already submitted to Mercy Health by Ana Ruiz on 3 Sep (Step-down RN job), under another record with the same email', matchedByEmail: true })],
      }),
    );
    const warning = q(fixture, 'duplicate-warning')!;
    expect(warning.getAttribute('role')).toBe('status');
    const items = fixture.nativeElement.querySelectorAll('[data-testid="duplicate-item"]');
    expect(items.length).toBe(2);
    expect(items[0].textContent).toContain('Devon Pike on 12 Sep');
    expect(items[1].textContent).toContain('under another record with the same email');
    expect(q(fixture, 'duplicate-hint')?.textContent).toContain('60-day window');
  });

  it('says it is blocked, as an alert, when the company refuses duplicates', () => {
    const fixture = render(makeDuplicateCheck({ blockDuplicates: true, isBlocked: true, items: [makeDuplicate()] }));
    expect(q(fixture, 'duplicate-warning')?.getAttribute('role')).toBe('alert');
    expect(q(fixture, 'duplicate-title')?.textContent).toContain('Blocked');
    expect(q(fixture, 'duplicate-hint')?.textContent).toContain('90 days');
  });

  it('can leave out the ticket\'s own submittals, and then shows nothing if that was all', () => {
    const check = makeDuplicateCheck({ blockDuplicates: true, isBlocked: true, items: [makeDuplicate({ isThisTicket: true })] });
    expect(q(render(check, true), 'duplicate-warning')).toBeNull();
    expect(q(render(check, false), 'duplicate-warning')).not.toBeNull();
  });
});
