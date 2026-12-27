import { signal } from '@angular/core';
import { provideUsAtlasStub } from '../../../shared/components/us-map/us-map.testing';
import { HelpPreferencesService } from '../../../shared/tours/help-preferences.service';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Observable, of, throwError } from 'rxjs';
import { CandidateLicenceStatesModel } from '../../../api/models/candidate-licence-states-model';
import { CompactModelConstants } from '../../../api/models/compact-model-constants';
import { LicenceKindConstants } from '../../../api/models/licence-kind-constants';
import { LicenceStatusConstants } from '../../../api/models/licence-status-constants';
import { CandidateCredentialService } from '../candidate-credential.service';
import { CandidateLicenceMapComponent } from './candidate-licence-map';

const states = (over: Partial<CandidateLicenceStatesModel> = {}): CandidateLicenceStatesModel => ({
  asOf: '2026-10-03',
  candidateId: 'c1',
  compactListSource: 'https://www.nursecompact.com/',
  compactListVerified: false,
  compactListWrittenOn: '2026-10-03',
  compacts: [],
  states: [],
  ...over,
});

describe('CandidateLicenceMapComponent', () => {
  const svc = { licenceStates: vi.fn<(id: string) => Observable<CandidateLicenceStatesModel>>() };
  let fixture: ComponentFixture<CandidateLicenceMapComponent>;
  const el = () => fixture.nativeElement as HTMLElement;
  const tile = (code: string) => el().querySelector(`[data-state="${code}"]`);

  function create() {
    TestBed.configureTestingModule({ imports: [CandidateLicenceMapComponent], providers: [{ provide: HelpPreferencesService, useValue: { hintsEnabled: signal(true) } }, { provide: CandidateCredentialService, useValue: svc }, provideUsAtlasStub()] });
    fixture = TestBed.createComponent(CandidateLicenceMapComponent);
    fixture.componentRef.setInput('candidateId', 'c1');
    fixture.detectChanges();
    return fixture.componentInstance;
  }

  beforeEach(() => svc.licenceStates.mockReset());

  it('draws a single-state licence solid, an expired one outlined (drawn, not counted), and a compact one hatched', () => {
    svc.licenceStates.mockReturnValue(
      of(
        states({
          states: [
            { state: 'OR', kind: LicenceKindConstants.Single, status: LicenceStatusConstants.Valid, expiresOn: '2027-01-02', credentialType: 'RN licence' },
            { state: 'CA', kind: LicenceKindConstants.Single, status: LicenceStatusConstants.Expired, expiresOn: '2026-08-01', credentialType: 'RN licence' },
            { state: 'TX', kind: LicenceKindConstants.Compact, status: LicenceStatusConstants.Valid, expiresOn: null, credentialType: 'Compact (NLC) licence' },
          ],
        }),
      ),
    );
    create();

    expect(svc.licenceStates).toHaveBeenCalledWith('c1');
    expect(el().querySelector('h3')?.textContent).toContain('Licensed in');
    expect(tile('OR')?.getAttribute('data-style')).toBe('solid');
    expect(tile('CA')?.getAttribute('data-style')).toBe('outline');
    expect(tile('TX')?.getAttribute('data-style')).toBe('hatch');
    expect(el().querySelector('[data-testid="us-map-summary"]')?.textContent).toContain('Can work in 2 states');
  });

  it('tells the reader the compact member list is unverified while the server says so, and only when a compact licence is shown', () => {
    const compact = { state: 'TX', kind: LicenceKindConstants.Compact, status: LicenceStatusConstants.Valid, expiresOn: null, credentialType: 'Compact (NLC) licence' };
    svc.licenceStates.mockReturnValue(of(states({ states: [compact] })));
    create();
    expect(el().querySelector('[data-testid="licence-provenance"]')?.textContent).toContain('has not yet been checked against https://www.nursecompact.com/');
    expect(el().querySelector('[data-testid="licence-provenance"]')?.textContent).toContain('3 Oct 2026');
  });

  it('shows no provenance note for single-state licences only, or once the list is verified', () => {
    svc.licenceStates.mockReturnValue(of(states({ states: [{ state: 'OR', kind: LicenceKindConstants.Single, status: LicenceStatusConstants.Valid, credentialType: 'RN licence' }] })));
    create();
    expect(el().querySelector('[data-testid="licence-provenance"]')).toBeNull();

    fixture.destroy();
    svc.licenceStates.mockReturnValue(of(states({ compactListVerified: true, states: [{ state: 'TX', kind: LicenceKindConstants.Compact, status: LicenceStatusConstants.Valid, credentialType: 'Compact (NLC) licence' }] })));
    TestBed.resetTestingModule();
    create();
    expect(el().querySelector('[data-testid="licence-provenance"]')).toBeNull();
  });

  it('says plainly that there is no verified licence', () => {
    svc.licenceStates.mockReturnValue(of(states()));
    create();
    expect(el().querySelector('[data-testid="us-map-empty"]')?.textContent).toContain('No verified state licences yet');
  });

  it('offers a retry when loading fails', () => {
    svc.licenceStates.mockReturnValue(throwError(() => ({ status: 500 })));
    create();
    expect(el().querySelector('[role="alert"]')?.textContent).toContain("Couldn't load the licence map");

    svc.licenceStates.mockReturnValue(of(states()));
    (el().querySelector('.licence-map__link') as HTMLButtonElement).click();
    fixture.detectChanges();
    expect(el().querySelector('[role="alert"]')).toBeNull();
    expect(svc.licenceStates).toHaveBeenCalledTimes(2);
  });

  it('lists each compact behind a state with whether it was checked against its source, and draws a privilege for its own state only', () => {
    svc.licenceStates.mockReturnValue(
      of(
        states({
          compacts: [
            { key: 'NLC', name: 'Nurse Licensure Compact', model: CompactModelConstants.Multistate, writtenOn: '2026-10-03', verified: true, verifiedOn: '2026-10-29', sourceUrl: 'https://www.nursecompact.com/' },
            { key: 'PT', name: 'PT Compact', model: CompactModelConstants.Privilege, writtenOn: '2026-10-29', verified: false, verifiedOn: null, sourceUrl: 'https://ptcompact.org/compact-map/' },
            { key: 'OT', name: 'OT Compact', model: CompactModelConstants.Privilege, writtenOn: '2026-10-29', verified: false, verifiedOn: null, sourceUrl: 'https://otcompact.gov/compact-map/' },
          ],
          states: [
            { state: 'TX', kind: LicenceKindConstants.Compact, status: LicenceStatusConstants.Valid, credentialType: 'Compact (NLC) licence', compactKey: 'NLC' },
            { state: 'OR', kind: LicenceKindConstants.CompactPrivilege, status: LicenceStatusConstants.Valid, credentialType: 'PT Compact privilege', compactKey: 'PT' },
          ],
        }),
      ),
    );
    create();
    const items = Array.from(el().querySelectorAll('[data-testid="licence-provenance-item"]')).map((i) => i.textContent?.replace(/\s+/g, ' ').trim());
    expect(items.length).toBe(2);
    expect(items[0]).toContain('checked against its source on 29 Oct 2026');
    expect(items[1]).toContain('PT Compact');
    expect(items[1]).toContain('not yet checked against its source');
    expect(items[1]).toContain('never expanded');
    expect(tile('OR')?.getAttribute('data-style')).toBe('privilege');
    expect(tile('WA')?.getAttribute('data-style')).toBe('none');
  });
});
