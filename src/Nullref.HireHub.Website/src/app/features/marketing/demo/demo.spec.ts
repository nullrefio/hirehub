import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { PublicCandidateAuthService } from '../../../api/services/public-candidate-auth.service';
import { PublicDemoService } from '../../../api/services/public-demo.service';
import { AuthService } from '../../../core/auth/auth.service';
import { DemoComponent } from './demo';

describe('DemoComponent', () => {
  it('renders the no-sign-up hero and the picker', () => {
    TestBed.configureTestingModule({
      imports: [DemoComponent],
      providers: [
        provideRouter([]),
        { provide: AuthService, useValue: {} },
        {
          provide: PublicDemoService,
          useValue: {
            apiV1PublicDemoStaffAccountsGet: () =>
              of([
                {
                  key: 'bw-admin',
                  tenantSlug: 'brightwater-analytics',
                  tenantName: 'Brightwater Analytics',
                  displayName: 'Alex Morgan',
                  persona: 'Admin',
                },
              ]),
          },
        },
        {
          provide: PublicCandidateAuthService,
          useValue: { apiV1PublicTenantSlugCandidateAuthDemoLinksGet: () => of([]) },
        },
      ],
    });
    const fixture = TestBed.createComponent(DemoComponent);
    fixture.detectChanges();
    const el: HTMLElement = fixture.nativeElement;
    expect(el.querySelector('h1')!.textContent).toContain('Try HireHub');
    expect(el.querySelector('app-demo-picker')).not.toBeNull();
    expect(el.querySelector('button[data-key="bw-admin"]')).not.toBeNull();
  });
});
