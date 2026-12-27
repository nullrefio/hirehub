import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, Router, provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { Permission } from '../../core/auth/auth.models';
import { AuthService } from '../../core/auth/auth.service';
import { SubmittalService } from './submittal.service';
import { SubmittalsPageComponent } from './submittals-page';

describe('SubmittalsPageComponent', () => {
  const list = vi.fn();

  function create(query: Record<string, string>) {
    list.mockReturnValue(of({ items: [], pageNumber: 1, pageSize: 10, totalItems: 0, totalPages: 0 }));
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        { provide: SubmittalService, useValue: { list } },
        { provide: AuthService, useValue: { currentUser: () => null, hasPermission: (p: Permission) => p === Permission.MoveTicketStage } },
        { provide: ActivatedRoute, useValue: { snapshot: { queryParamMap: { get: (k: string) => query[k] ?? null } } } },
      ],
    });
    const fixture = TestBed.createComponent(SubmittalsPageComponent);
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    fixture.detectChanges();
    return { fixture, navigate, el: fixture.nativeElement as HTMLElement };
  }

  beforeEach(() => list.mockReset());

  it('starts on the filters and the client named in the address', () => {
    const { el } = create({ awaiting: '1', clientId: 'c1', clientName: 'Mercy Health' });

    expect(list).toHaveBeenCalledWith(expect.objectContaining({ awaiting: true, clientId: 'c1' }));
    expect(el.querySelector('[data-testid="scope-banner"]')?.textContent).toContain('Mercy Health');
    expect(el.querySelector('[data-testid="chip-awaiting"]')?.getAttribute('aria-pressed')).toBe('true');
    expect(el.querySelector('[data-testid="chip-mine"]')?.getAttribute('aria-pressed')).toBe('false');
  });

  it('has no banner and asks for everything without a client', () => {
    const { el } = create({});

    expect(el.querySelector('[data-testid="scope-banner"]')).toBeNull();
    expect(list).toHaveBeenCalledWith(expect.objectContaining({ clientId: undefined }));
  });

  it('writes the filters into the address when a chip is pressed, keeping the client', () => {
    const { el, navigate } = create({ clientId: 'c1', clientName: 'Mercy Health' });

    (el.querySelector('[data-testid="chip-no-reply"]') as HTMLButtonElement).click();

    expect(navigate).toHaveBeenLastCalledWith([], expect.objectContaining({ queryParams: { clientId: 'c1', clientName: 'Mercy Health', noReply: '1' } }));
    expect(list).toHaveBeenLastCalledWith(expect.objectContaining({ noReply: true, clientId: 'c1', pageNumber: 1 }));
  });

  it('drops the client, keeps the filters, and reloads for everyone', () => {
    const { el, fixture, navigate } = create({ clientId: 'c1', clientName: 'Mercy Health', mine: '1' });

    (el.querySelector('[data-testid="scope-banner-clear"]') as HTMLButtonElement).click();
    fixture.detectChanges();

    expect(navigate).toHaveBeenLastCalledWith([], expect.objectContaining({ queryParams: { mine: '1' } }));
    expect(el.querySelector('[data-testid="scope-banner"]')).toBeNull();
    expect(list).toHaveBeenLastCalledWith(expect.objectContaining({ mine: true, clientId: undefined }));
  });
});
