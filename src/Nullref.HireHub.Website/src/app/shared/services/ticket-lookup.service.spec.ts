import { TestBed } from '@angular/core/testing';
import { Subject, of, throwError } from 'rxjs';
import { SessionCache } from '../../core/auth/session-cache';
import { UserService } from '../../features/admin/users/user.service';
import { CandidateService } from './candidate.service';
import { JobService } from './job.service';
import { TicketLookupService } from './ticket-lookup.service';

describe('TicketLookupService', () => {
  let candidates: { listAll: ReturnType<typeof vi.fn> };
  let jobs: { list: ReturnType<typeof vi.fn> };
  let users: { listDirectory: ReturnType<typeof vi.fn> };
  let service: TicketLookupService;

  beforeEach(() => {
    candidates = {
      listAll: vi.fn(() =>
        of({ items: [{ id: 'c1', firstName: 'Ann', lastName: 'Lee' }], totalItems: 1 }),
      ),
    };
    jobs = { list: vi.fn(() => of([{ id: 'j1', title: 'Engineer', pipelineId: 'p1' }])) };
    users = { listDirectory: vi.fn(() => of([{ userId: 'u1', firstName: 'Bob', lastName: '' }])) };
    TestBed.configureTestingModule({
      providers: [
        { provide: CandidateService, useValue: candidates },
        { provide: JobService, useValue: jobs },
        { provide: UserService, useValue: users },
      ],
    });
    service = TestBed.inject(TicketLookupService);
  });

  it('returns fallbacks before anything is loaded', () => {
    expect(service.candidateName('c1')).toBe('Unknown candidate');
    expect(service.jobTitle('j1')).toBe('Unknown role');
    expect(service.jobPipelineId('j1')).toBeUndefined();
    expect(service.userName('u1')).toBeUndefined();
    expect(service.userOptions()).toEqual([]);
  });

  it('ensureLoaded populates the lookups and trims names', () => {
    service.ensureLoaded().subscribe();
    expect(service.candidateName('c1')).toBe('Ann Lee');
    expect(service.candidateName('nope')).toBe('Unknown candidate');
    expect(service.jobTitle('j1')).toBe('Engineer');
    expect(service.jobTitle('nope')).toBe('Unknown role');
    expect(service.userName('u1')).toBe('Bob');
    expect(service.userOptions()).toEqual([{ id: 'u1', name: 'Bob' }]);
  });

  it('ensureLoaded resolves jobPipelineId from the job list', () => {
    service.ensureLoaded().subscribe();
    expect(service.jobPipelineId('j1')).toBe('p1');
    expect(service.jobPipelineId('nope')).toBeUndefined();
  });

  it('SessionCache.clearAll empties the maps and forces a refetch', () => {
    service.ensureLoaded().subscribe();
    expect(service.userName('u1')).toBe('Bob');

    TestBed.inject(SessionCache).clearAll();
    expect(service.userName('u1')).toBeUndefined();
    expect(service.jobPipelineId('j1')).toBeUndefined();

    users.listDirectory.mockReturnValue(of([{ userId: 'u2', firstName: 'Cy', lastName: '' }]));
    service.ensureLoaded().subscribe();
    expect(jobs.list).toHaveBeenCalledTimes(2);
    expect(service.userName('u2')).toBe('Cy');
    expect(service.userName('u1')).toBeUndefined();
  });

  it('does not cache a load in which a lookup failed', () => {
    users.listDirectory.mockReturnValueOnce(throwError(() => new Error('403')));
    service.ensureLoaded().subscribe();
    expect(service.userName('u1')).toBeUndefined();

    service.ensureLoaded().subscribe();
    expect(users.listDirectory).toHaveBeenCalledTimes(2);
    expect(service.userName('u1')).toBe('Bob');
  });

  it('ignores a load that was overtaken by a reset', () => {
    const late = new Subject<{ userId: string; firstName: string; lastName: string }[]>();
    users.listDirectory.mockReturnValueOnce(late);
    service.ensureLoaded().subscribe();

    TestBed.inject(SessionCache).clearAll();
    late.next([{ userId: 'old', firstName: 'Stale', lastName: '' }]);
    late.complete();

    expect(service.userName('old')).toBeUndefined();
  });

  it('ensureLoaded fetches only once', () => {
    service.ensureLoaded().subscribe();
    service.ensureLoaded().subscribe();
    expect(candidates.listAll).toHaveBeenCalledTimes(1);
    expect(jobs.list).toHaveBeenCalledTimes(1);
    expect(users.listDirectory).toHaveBeenCalledTimes(1);
  });

  it('degrades gracefully when a source fails (e.g. a 403 on /users)', () => {
    users.listDirectory.mockReturnValue(throwError(() => new Error('403')));
    jobs.list.mockReturnValue(throwError(() => new Error('500')));
    candidates.listAll.mockReturnValue(throwError(() => new Error('500')));
    let done = false;
    service.ensureLoaded().subscribe(() => (done = true));
    expect(done).toBe(true);
    expect(service.candidateName('c1')).toBe('Unknown candidate');
    expect(service.userOptions()).toEqual([]);
  });

  it('one failing source does not discard the others', () => {
    users.listDirectory.mockReturnValue(throwError(() => new Error('403')));
    service.ensureLoaded().subscribe();
    expect(service.candidateName('c1')).toBe('Ann Lee');
    expect(service.jobTitle('j1')).toBe('Engineer');
    expect(service.userName('u1')).toBeUndefined();
  });
});
