import { signal } from '@angular/core';
import { Subject, of, throwError } from 'rxjs';
import { StarterStepResult } from '../../shared/models/starter';
import { ApplyRow, allApplied, initialApplyRows, runStarterApply } from './starter-apply';

const ORDER = ['policies', 'roles', 'emails', 'reasons', 'offers', 'fields', 'credentials', 'pipelines', 'automations', 'views'];
const ok = (step: string, created = 2, skipped = 1): StarterStepResult => ({ step, created, skipped, message: null });

describe('starter apply sequencing', () => {
  it('lists the ten steps in the order the server needs them', () => {
    expect(initialApplyRows().map((r) => r.step)).toEqual(ORDER);
  });

  it('calls every step once, in order, and ends all done', () => {
    const rows = signal<ApplyRow[]>(initialApplyRows());
    const calls: string[] = [];
    let result: boolean | undefined;
    runStarterApply((step) => {
      calls.push(step);
      return of(ok(step));
    }, rows).subscribe((r) => (result = r));
    expect(calls).toEqual(ORDER);
    expect(result).toBe(true);
    expect(allApplied(rows())).toBe(true);
    expect(rows()[0]).toMatchObject({ state: 'done', created: 2, skipped: 1 });
  });

  it('waits for a step to finish before starting the next', () => {
    const rows = signal<ApplyRow[]>(initialApplyRows());
    const first = new Subject<StarterStepResult>();
    const calls: string[] = [];
    runStarterApply((step) => {
      calls.push(step);
      return step === 'policies' ? first : of(ok(step));
    }, rows).subscribe();
    expect(calls).toEqual(['policies']);
    expect(rows()[0].state).toBe('running');
    expect(rows()[1].state).toBe('pending');
    first.next(ok('policies'));
    first.complete();
    expect(calls.length).toBe(10);
  });

  it('stops at the first error, shows its message and does not call later steps', () => {
    const rows = signal<ApplyRow[]>(initialApplyRows());
    const calls: string[] = [];
    let result: boolean | undefined;
    runStarterApply((step) => {
      calls.push(step);
      return step === 'reasons' ? throwError(() => ({ error: { message: 'Template missing' } })) : of(ok(step));
    }, rows).subscribe((r) => (result = r));
    expect(calls).toEqual(['policies', 'roles', 'emails', 'reasons']);
    expect(result).toBe(false);
    expect(rows().map((r) => r.state)).toEqual(['done', 'done', 'done', 'failed', 'pending', 'pending', 'pending', 'pending', 'pending']);
    expect(rows()[3].message).toBe('Template missing');
    expect(allApplied(rows())).toBe(false);
  });

  it('resumes on retry: finished steps are not called again, the failed one is', () => {
    const rows = signal<ApplyRow[]>(initialApplyRows());
    let fail = true;
    const calls: string[] = [];
    const apply = (step: string) => {
      calls.push(step);
      return fail && step === 'fields' ? throwError(() => ({ status: 500 })) : of(ok(step));
    };
    runStarterApply(apply, rows).subscribe();
    expect(calls).toEqual(ORDER.slice(0, 6));
    expect(rows()[5].state).toBe('failed');
    expect(rows()[5].message).toContain('try again');

    fail = false;
    calls.length = 0;
    let result: boolean | undefined;
    runStarterApply(apply, rows).subscribe((r) => (result = r));
    expect(calls).toEqual(ORDER.slice(5));
    expect(result).toBe(true);
    expect(rows()[5]).toMatchObject({ state: 'done', message: null });
    expect(allApplied(rows())).toBe(true);
  });

  it('does nothing and reports success when everything is already done', () => {
    const rows = signal<ApplyRow[]>(initialApplyRows().map((r) => ({ ...r, state: 'done' as const })));
    const apply = vi.fn();
    let result: boolean | undefined;
    runStarterApply(apply, rows).subscribe((r) => (result = r));
    expect(apply).not.toHaveBeenCalled();
    expect(result).toBe(true);
  });
});
