import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { of, throwError } from 'rxjs';
import { Permission } from '../../../core/auth/auth.models';
import { AuthService } from '../../../core/auth/auth.service';
import { SetupStatus } from '../../../shared/models/setup';
import { SetupService } from '../../../shared/services/setup.service';
import { HelpPreferencesService } from '../../../shared/tours/help-preferences.service';
import { SetupCardComponent } from './setup-card';

const status = (over: Partial<SetupStatus> = {}): SetupStatus => ({
  companyProfileDone: true,
  pipelineReady: true,
  firstJobCreated: true,
  firstJobPosted: false,
  teammateAdded: false,
  ...over,
});

describe('SetupCardComponent', () => {
  const statusFn = vi.fn();
  const dismissed = signal(false);
  const dismissSetupCard = vi.fn(() => dismissed.set(true));
  let canManage = true;

  function create() {
    TestBed.configureTestingModule({
      imports: [SetupCardComponent],
      providers: [
        provideRouter([]),
        { provide: SetupService, useValue: { status: statusFn } },
        { provide: AuthService, useValue: { hasPermission: (p: Permission) => canManage && p === Permission.ManageCompanySettings } },
        { provide: HelpPreferencesService, useValue: { setupCardDismissed: dismissed, dismissSetupCard } },
      ],
    });
    const fixture = TestBed.createComponent(SetupCardComponent);
    fixture.detectChanges();
    return { fixture, el: fixture.nativeElement as HTMLElement };
  }

  beforeEach(() => {
    statusFn.mockReset().mockReturnValue(of(status()));
    dismissSetupCard.mockClear();
    dismissed.set(false);
    canManage = true;
  });

  it('shows "Getting started (7 of 9)" with the next step and a link to the wizard while a step is not done', () => {
    const { el } = create();
    expect(el.textContent).toContain('Getting started (7 of 9)');
    expect(el.textContent).toContain('post it is next');
    expect(el.querySelector('a[href="/setup"]')).not.toBeNull();
  });

  it('is hidden once every step is done', () => {
    statusFn.mockReturnValue(of(status({ firstJobPosted: true, teammateAdded: true })));
    expect(create().el.textContent?.trim()).toBe('');
  });

  it('is hidden, and asks nothing, for someone who cannot manage company settings', () => {
    canManage = false;
    expect(create().el.textContent?.trim()).toBe('');
    expect(statusFn).not.toHaveBeenCalled();
  });

  it('is hidden, and asks nothing, after it was dismissed', () => {
    dismissed.set(true);
    expect(create().el.textContent?.trim()).toBe('');
    expect(statusFn).not.toHaveBeenCalled();
  });

  it('is hidden when the status cannot be loaded', () => {
    statusFn.mockReturnValue(throwError(() => ({ status: 403 })));
    expect(create().el.textContent?.trim()).toBe('');
  });

  it('dismisses through the help preferences and disappears', () => {
    const { fixture, el } = create();
    (el.querySelector('.setup-card-banner__dismiss') as HTMLButtonElement).click();
    fixture.detectChanges();
    expect(dismissSetupCard).toHaveBeenCalledTimes(1);
    expect(el.textContent?.trim()).toBe('');
  });
});
