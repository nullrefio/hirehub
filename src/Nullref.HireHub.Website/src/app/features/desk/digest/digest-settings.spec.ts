import { TestBed } from '@angular/core/testing';
import { HttpErrorResponse } from '@angular/common/http';
import { of, throwError } from 'rxjs';
import { DigestChannelConstants as C } from '../../../api/models/digest-channel-constants';
import { DigestOptionsModel } from '../../../api/models/digest-options-model';
import { DigestSectionConstants as S } from '../../../api/models/digest-section-constants';
import { ScheduledDigestModel } from '../../../api/models/scheduled-digest-model';
import { ToastService } from '../../../shared/notifications/toast.service';
import { ConfirmService } from '../../../shared/services/confirm.service';
import { DigestSettingsComponent } from './digest-settings';
import { DigestService } from './digest.service';

const mondayEmail: ScheduledDigestModel = {
  id: 'd1', dayOfWeek: 1, hour: 8, timeZone: 'America/Chicago', channel: C.Email, sections: [S.Desk, S.Queues], isActive: true, nextSendAt: '2026-10-05T13:00:00Z',
};
const fridayChat: ScheduledDigestModel = {
  id: 'd2', dayOfWeek: 5, hour: 16, timeZone: 'America/Chicago', channel: C.Chat, chatChannelId: 'c1', chatChannelName: '#recruiting', sections: [S.Desk], isActive: false,
  lastError: 'The chat channel is switched off.',
};
const options: DigestOptionsModel = { channels: [{ id: 'c1', name: '#recruiting', provider: 'Slack' as never }], canIncludeSpread: true, canIncludeQueues: true, maxDigests: 10 };

describe('DigestSettingsComponent (Chunk 63d)', () => {
  const api = { list: vi.fn(), options: vi.fn(), create: vi.fn(), update: vi.fn(), delete: vi.fn(), sendNow: vi.fn() };
  const toast = { success: vi.fn(), error: vi.fn() };
  const confirm = { confirmDelete: vi.fn() };
  let fixture: ReturnType<typeof TestBed.createComponent<DigestSettingsComponent>>;
  const el = () => fixture.nativeElement as HTMLElement;
  const q = (id: string) => el().querySelector(`[data-testid="${id}"]`) as HTMLElement | null;

  function create(): DigestSettingsComponent {
    TestBed.configureTestingModule({
      imports: [DigestSettingsComponent],
      providers: [
        { provide: DigestService, useValue: api },
        { provide: ToastService, useValue: toast },
        { provide: ConfirmService, useValue: confirm },
      ],
    });
    fixture = TestBed.createComponent(DigestSettingsComponent);
    fixture.detectChanges();
    return fixture.componentInstance;
  }

  function openPanel(): DigestSettingsComponent {
    const c = create();
    q('digest-toggle')!.click();
    fixture.detectChanges();
    return c;
  }

  beforeEach(() => {
    api.list.mockReset().mockReturnValue(of([mondayEmail, fridayChat]));
    api.options.mockReset().mockReturnValue(of(options));
    api.create.mockReset().mockReturnValue(of(mondayEmail));
    api.update.mockReset().mockReturnValue(of(mondayEmail));
    api.delete.mockReset().mockReturnValue(of(undefined));
    api.sendNow.mockReset().mockReturnValue(of({ sent: true, error: null, digest: mondayEmail }));
    toast.success.mockReset();
    toast.error.mockReset();
    confirm.confirmDelete.mockReset().mockResolvedValue(true);
  });

  it('loads nothing until it is opened', () => {
    create();
    expect(api.options).not.toHaveBeenCalled();
    expect(api.list).not.toHaveBeenCalled();
    expect(q('digest-panel')).toBeNull();
    expect(q('digest-toggle')?.getAttribute('aria-expanded')).toBe('false');
  });

  it('opens, loads once and lists each digest in words', () => {
    openPanel();
    expect(api.options).toHaveBeenCalledTimes(1);
    expect(q('digest-toggle')?.getAttribute('aria-expanded')).toBe('true');
    const first = q('digest-row-d1')!;
    expect(first.textContent).toContain('Mondays at 8:00 AM, America/Chicago');
    expect(first.textContent).toContain('E-mailed to you: My desk, Queues');
    expect(first.textContent).toContain('Next: Mon, Oct 5, 8:00 AM');
    const second = q('digest-row-d2')!;
    expect(second.textContent).toContain('Posted in #recruiting');
    expect(second.textContent).toContain('Switched off');
    expect(second.textContent).toContain('The last one did not go out: The chat channel is switched off.');
  });

  it('does not load a second time when closed and opened again', () => {
    openPanel();
    q('digest-toggle')!.click();
    q('digest-toggle')!.click();
    fixture.detectChanges();
    expect(api.options).toHaveBeenCalledTimes(1);
  });

  it('says so when there is no digest yet', () => {
    api.list.mockReturnValue(of([]));
    openPanel();
    expect(q('digest-empty')?.textContent).toContain('no weekly digest');
  });

  it('shows a load failure in words, with a retry', () => {
    api.options.mockReturnValue(throwError(() => new HttpErrorResponse({ status: 500 })));
    openPanel();
    expect(q('digest-error')?.textContent).toContain('Could not load your digests.');
    api.options.mockReturnValue(of(options));
    (q('digest-error')!.querySelector('button') as HTMLButtonElement).click();
    fixture.detectChanges();
    expect(q('digest-list')).not.toBeNull();
  });

  it('adds a digest from the defaults, as an e-mail on Monday at 8', () => {
    const c = openPanel();
    c.startCreate();
    fixture.detectChanges();
    expect(q('digest-form')).not.toBeNull();
    c.submit();
    expect(api.create).toHaveBeenCalledTimes(1);
    expect(api.create.mock.calls[0][0]).toMatchObject({ dayOfWeek: 1, hour: 8, channel: C.Email, chatChannelId: null, sections: [S.Desk, S.Queues], isActive: true });
    expect(toast.success).toHaveBeenCalledWith('Digest added.');
  });

  it('refuses a form with no section, in words, without calling the server', () => {
    const c = openPanel();
    c.startCreate();
    c.setSection(S.Desk, { target: { checked: false } } as unknown as Event);
    c.setSection(S.Queues, { target: { checked: false } } as unknown as Event);
    c.submit();
    fixture.detectChanges();
    expect(api.create).not.toHaveBeenCalled();
    expect(q('digest-form-error')?.textContent).toContain('Pick at least one section.');
  });

  it('offers the chat channel picker only when the user can see channels, and drops the spread for chat', () => {
    const c = openPanel();
    c.startCreate();
    c.setSection(S.Spread, { target: { checked: true } } as unknown as Event);
    fixture.detectChanges();
    expect(q('digest-section-Spread')).not.toBeNull();
    c.setChannel({ target: { value: C.Chat } } as unknown as Event);
    fixture.detectChanges();
    expect(q('digest-chat-channel')).not.toBeNull();
    expect(q('digest-section-Spread')).toBeNull();
    expect(c.form().sections).not.toContain(S.Spread);
  });

  it('does not offer chat or the spread to a user without them', () => {
    api.options.mockReturnValue(of({ channels: [], canIncludeSpread: false, canIncludeQueues: true, maxDigests: 10 }));
    const c = openPanel();
    c.startCreate();
    fixture.detectChanges();
    expect(q('digest-channel')).toBeNull();
    expect(q('digest-section-Spread')).toBeNull();
  });

  it('shows the server\'s reason when a save is refused', () => {
    api.create.mockReturnValue(throwError(() => new HttpErrorResponse({ status: 422, error: { detail: 'You can keep up to 10 digests.' } })));
    const c = openPanel();
    c.startCreate();
    c.submit();
    fixture.detectChanges();
    expect(q('digest-form-error')).not.toBeNull();
    expect(toast.success).not.toHaveBeenCalled();
  });

  it('edits a digest in place', () => {
    const c = openPanel();
    c.startEdit(mondayEmail);
    c.setHour({ target: { value: '9' } } as unknown as Event);
    c.submit();
    expect(api.update).toHaveBeenCalledTimes(1);
    expect(api.update.mock.calls[0][0]).toBe('d1');
    expect(api.update.mock.calls[0][1]).toMatchObject({ hour: 9, dayOfWeek: 1 });
    expect(toast.success).toHaveBeenCalledWith('Digest updated.');
  });

  it('asks before removing, and removes', async () => {
    const c = openPanel();
    await c.remove(mondayEmail);
    expect(confirm.confirmDelete).toHaveBeenCalled();
    expect(api.delete).toHaveBeenCalledWith('d1');
    confirm.confirmDelete.mockResolvedValue(false);
    api.delete.mockClear();
    await c.remove(mondayEmail);
    expect(api.delete).not.toHaveBeenCalled();
  });

  it('sends now and says it was sent, or why it was not', () => {
    const c = openPanel();
    c.sendNow(mondayEmail);
    fixture.detectChanges();
    expect(q('digest-notice')?.textContent).toContain('Sent just now.');

    api.sendNow.mockReturnValue(of({ sent: false, error: 'The e-mail could not be sent.', digest: mondayEmail }));
    c.sendNow(mondayEmail);
    fixture.detectChanges();
    expect(q('digest-notice')?.textContent).toContain('Not sent: The e-mail could not be sent.');
  });

  it('stops offering more at the limit', () => {
    api.options.mockReturnValue(of({ ...options, maxDigests: 2 }));
    openPanel();
    expect((q('digest-add')!.querySelector('button') ?? q('digest-add')) as HTMLElement).toBeTruthy();
    expect(el().textContent).toContain('You have the most digests allowed (2).');
  });
});
