import { TestBed } from '@angular/core/testing';
import { ConfirmService } from './confirm.service';

describe('ConfirmService', () => {
  function create(): ConfirmService {
    TestBed.configureTestingModule({});
    return TestBed.inject(ConfirmService);
  }

  it('exposes a pending request with defaults and resolves true on confirm', async () => {
    const service = create();
    const result = service.confirm({ title: 'Sure?', message: 'Really?' });
    expect(service.pending()?.options).toEqual({
      title: 'Sure?',
      message: 'Really?',
      confirmLabel: 'Confirm',
      cancelLabel: 'Cancel',
      destructive: false,
    });
    service.resolve(true);
    expect(await result).toBe(true);
    expect(service.pending()).toBeNull();
  });

  it('resolves false on cancel', async () => {
    const service = create();
    const result = service.confirm({ title: 'a', message: 'b' });
    service.resolve(false);
    expect(await result).toBe(false);
  });

  it('confirmDelete builds a destructive Delete prompt', () => {
    const service = create();
    void service.confirmDelete('field "Salary"');
    const options = service.pending()!.options;
    expect(options.title).toBe('Delete field "Salary"?');
    expect(options.confirmLabel).toBe('Delete');
    expect(options.destructive).toBe(true);
    expect(options.message).toContain("can't be undone");
  });

  it('a newer request cancels an unanswered older one', async () => {
    const service = create();
    const first = service.confirm({ title: '1', message: '1' });
    const second = service.confirm({ title: '2', message: '2' });
    expect(await first).toBe(false);
    service.resolve(true);
    expect(await second).toBe(true);
  });

  it('resolve with nothing pending is a no-op', () => {
    expect(() => create().resolve(true)).not.toThrow();
  });
});
