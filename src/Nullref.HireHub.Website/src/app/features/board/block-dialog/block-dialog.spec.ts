import { ComponentFixture, TestBed } from '@angular/core/testing';
import { BLOCK_REASON_MAX, BLOCK_REASON_MIN, BlockDialogComponent } from './block-dialog';

describe('BlockDialogComponent', () => {
  let fixture: ComponentFixture<BlockDialogComponent>;
  let el: HTMLElement;
  let confirmed: ReturnType<typeof vi.fn>;
  let cancelled: ReturnType<typeof vi.fn>;

  function render(inputs: { initialReason?: string; saving?: boolean } = {}): void {
    fixture = TestBed.createComponent(BlockDialogComponent);
    fixture.componentRef.setInput('candidateName', 'Alice Smith');
    fixture.componentRef.setInput('initialReason', inputs.initialReason ?? '');
    fixture.componentRef.setInput('saving', inputs.saving ?? false);
    confirmed = vi.fn();
    cancelled = vi.fn();
    fixture.componentInstance.confirmed.subscribe(confirmed);
    fixture.componentInstance.cancelled.subscribe(cancelled);
    fixture.detectChanges();
    el = fixture.nativeElement as HTMLElement;
  }
  const box = () => el.querySelector('textarea') as HTMLTextAreaElement;
  const type = (value: string) => {
    box().value = value;
    box().dispatchEvent(new Event('input'));
    fixture.detectChanges();
  };
  const submit = () => {
    el.querySelector('form')!.dispatchEvent(new Event('submit'));
    fixture.detectChanges();
  };

  beforeEach(() => TestBed.configureTestingModule({ imports: [BlockDialogComponent] }));

  it('mirrors the server limits', () => {
    expect(BLOCK_REASON_MIN).toBe(3);
    expect(BLOCK_REASON_MAX).toBe(280);
  });

  it('names the candidate and starts empty with a live counter', () => {
    render();
    expect(el.textContent).toContain('Alice Smith');
    expect(box().value).toBe('');
    expect(el.querySelector('.block-dialog__count')?.textContent?.trim()).toBe('0 / 280');
    type('Waiting on refs');
    expect(el.querySelector('.block-dialog__count')?.textContent?.trim()).toBe('15 / 280');
  });

  it('starts from the current reason when changing a block', () => {
    render({ initialReason: 'Waiting on background check' });
    expect(box().value).toBe('Waiting on background check');
  });

  it('emits the trimmed reason on submit', () => {
    render();
    type('   Waiting on references  ');
    submit();
    expect(confirmed).toHaveBeenCalledWith('Waiting on references');
  });

  it.each(['', '  ', 'ab', '  a  '])('refuses %j (under 3 characters after trimming) and shows the error', (value) => {
    render();
    type(value);
    submit();
    expect(confirmed).not.toHaveBeenCalled();
    expect(el.textContent).toContain('Enter a reason of 3 to 280 characters.');
  });

  it('accepts exactly 3 and exactly 280 characters, and refuses 281', () => {
    render();
    type('abc');
    submit();
    expect(confirmed).toHaveBeenCalledWith('abc');

    render();
    type('x'.repeat(280));
    submit();
    expect(confirmed).toHaveBeenCalledWith('x'.repeat(280));

    render();
    type('x'.repeat(281));
    submit();
    expect(confirmed).not.toHaveBeenCalled();
    expect(el.textContent).toContain('Enter a reason of 3 to 280 characters.');
  });

  it('does not nag before the person has touched the box', () => {
    render();
    expect(el.textContent).not.toContain('Enter a reason of');
  });

  it('blocks a double submit while saving', () => {
    render({ saving: true });
    type('Waiting on references');
    submit();
    expect(confirmed).not.toHaveBeenCalled();
    expect(el.querySelector('button[type=submit]')?.textContent).toContain('Saving');
  });

  it('cancels through the Cancel button', () => {
    render();
    const cancel = [...el.querySelectorAll('button')].find((b) => b.textContent?.trim() === 'Cancel')!;
    cancel.click();
    expect(cancelled).toHaveBeenCalledTimes(1);
  });
});
