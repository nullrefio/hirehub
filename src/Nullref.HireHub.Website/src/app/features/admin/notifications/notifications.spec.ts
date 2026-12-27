import { TestBed } from '@angular/core/testing';
import { NEVER, of, throwError } from 'rxjs';
import { ChatEventKindConstants } from '../../../api/models/chat-event-kind-constants';
import { ChatProviderConstants } from '../../../api/models/chat-provider-constants';
import { ToastService } from '../../../shared/notifications/toast.service';
import { ChatChannelService } from '../../../shared/services/chat-channel.service';
import { ConfirmService } from '../../../shared/services/confirm.service';
import { NotificationsComponent } from './notifications';

describe('NotificationsComponent', () => {
  const c1 = {
    id: 'c1',
    name: 'Recruiting',
    provider: ChatProviderConstants.Slack,
    webhookUrlHint: 'abc123',
    events: [ChatEventKindConstants.NewApplication],
    includeCandidateNames: true,
    isActive: true,
    lastDeliveredAt: null,
    lastError: null,
  };
  const svc = { list: vi.fn(), create: vi.fn(), update: vi.fn(), delete: vi.fn(), test: vi.fn() };
  const confirmSvc = { confirmDelete: vi.fn().mockResolvedValue(true) };
  const toast = { success: vi.fn(), error: vi.fn() };
  let fixture: ReturnType<typeof TestBed.createComponent<NotificationsComponent>>;

  function create(): NotificationsComponent {
    TestBed.configureTestingModule({
      imports: [NotificationsComponent],
      providers: [
        { provide: ChatChannelService, useValue: svc },
        { provide: ConfirmService, useValue: confirmSvc },
        { provide: ToastService, useValue: toast },
      ],
    });
    fixture = TestBed.createComponent(NotificationsComponent);
    fixture.detectChanges();
    return fixture.componentInstance;
  }

  beforeEach(() => {
    svc.list.mockReset().mockReturnValue(of([c1]));
    svc.create.mockReset();
    svc.update.mockReset();
    svc.delete.mockReset();
    svc.test.mockReset();
    confirmSvc.confirmDelete.mockReset().mockResolvedValue(true);
    toast.success.mockReset();
    toast.error.mockReset();
  });

  it('loads channels and shows only the hint, never a URL', () => {
    const c = create();
    expect(c.channels()).toEqual([c1]);
    const text = (fixture.nativeElement as HTMLElement).textContent ?? '';
    expect(text).toContain('abc123');
    expect(text).not.toContain('https://');
  });

  it('falls back to an empty list when loading fails', () => {
    svc.list.mockReturnValue(throwError(() => new Error('x')));
    const c = create();
    expect(c.channels()).toEqual([]);
    expect(c.loading()).toBe(false);
  });

  it('requires a webhook URL when creating', () => {
    const c = create();
    c.startCreate();
    c.form.patchValue({ name: 'Ops' });
    c.submit();
    expect(svc.create).not.toHaveBeenCalled();
    expect(toast.error).toHaveBeenCalled();
  });

  it('creates a channel with the ticked events', () => {
    const created = { ...c1, id: 'c2', name: 'Ops' };
    svc.create.mockReturnValue(of(created));
    const c = create();
    c.startCreate();
    c.form.patchValue({ name: ' Ops ', webhookUrl: ' https://hooks.slack.com/services/T/B/x ' });
    c.toggleEvent(ChatEventKindConstants.OfferAccepted, true);
    c.toggleEvent(ChatEventKindConstants.OfferAccepted, true);
    c.submit();
    expect(svc.create).toHaveBeenCalledWith({
      name: 'Ops',
      provider: ChatProviderConstants.Slack,
      webhookUrl: 'https://hooks.slack.com/services/T/B/x',
      events: [ChatEventKindConstants.OfferAccepted],
      includeCandidateNames: true,
      isActive: true,
    });
    expect(c.channels().map((x) => x.id)).toEqual(['c1', 'c2']);
    expect(c.showForm()).toBe(false);
  });

  it('edits without a URL so the saved one is kept', () => {
    svc.update.mockReturnValue(of({ ...c1, name: 'Renamed' }));
    const c = create();
    c.startEdit(c1);
    expect(c.selectedEvents()).toEqual([ChatEventKindConstants.NewApplication]);
    c.form.patchValue({ name: 'Renamed' });
    c.submit();
    expect(svc.update).toHaveBeenCalledWith('c1', expect.objectContaining({ name: 'Renamed', webhookUrl: null }));
    expect(c.channels()[0].name).toBe('Renamed');
  });

  it('shows a server error when saving fails', () => {
    svc.create.mockReturnValue(throwError(() => ({ error: { message: 'Bad host' } })));
    const c = create();
    c.startCreate();
    c.form.patchValue({ name: 'Ops', webhookUrl: 'https://x' });
    c.submit();
    expect(toast.error).toHaveBeenCalled();
    expect(c.saving()).toBe(false);
  });

  it('unticks an event', () => {
    const c = create();
    c.startEdit(c1);
    c.toggleEvent(ChatEventKindConstants.NewApplication, false);
    expect(c.selectedEvents()).toEqual([]);
    expect(c.eventsText({ ...c1, events: [] })).toBe('None');
  });

  it('sends a test and updates the row', () => {
    svc.test.mockReturnValue(of({ succeeded: true, channel: { ...c1, lastDeliveredAt: '2026-09-30T10:00:00Z' } }));
    const c = create();
    c.sendTest(c1);
    expect(toast.success).toHaveBeenCalled();
    expect(c.channels()[0].lastDeliveredAt).toBe('2026-09-30T10:00:00Z');
    expect(c.testingId()).toBeNull();
  });

  it('reports a failed test', () => {
    svc.test.mockReturnValue(of({ succeeded: false, error: 'Rejected (404)', channel: { ...c1, lastError: 'Rejected (404)' } }));
    const c = create();
    c.sendTest(c1);
    expect(toast.error).toHaveBeenCalledWith('Rejected (404)');
    expect(c.channels()[0].lastError).toBe('Rejected (404)');
  });

  it('ignores a second test while one is in flight', () => {
    svc.test.mockReturnValue(NEVER);
    const c = create();
    c.sendTest(c1);
    c.sendTest(c1);
    expect(svc.test).toHaveBeenCalledTimes(1);
  });

  it('deletes after confirmation and restores the row on failure', async () => {
    svc.delete.mockReturnValue(throwError(() => new Error('x')));
    const c = create();
    await c.remove(c1);
    expect(c.channels()).toEqual([c1]);
    expect(toast.error).toHaveBeenCalled();
    svc.delete.mockReturnValue(of(undefined));
    await c.remove(c1);
    expect(c.channels()).toEqual([]);
  });

  it('does not delete when the confirmation is declined', async () => {
    confirmSvc.confirmDelete.mockResolvedValue(false);
    const c = create();
    await c.remove(c1);
    expect(svc.delete).not.toHaveBeenCalled();
  });
});
