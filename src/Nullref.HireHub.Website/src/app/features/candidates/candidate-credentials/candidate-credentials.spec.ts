import { signal } from '@angular/core';
import { HelpPreferencesService } from '../../../shared/tours/help-preferences.service';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Observable, of, throwError } from 'rxjs';
import { Permission } from '../../../core/auth/auth.models';
import { AuthService } from '../../../core/auth/auth.service';
import { CandidateCredentialModel } from '../../../api/models/candidate-credential-model';
import { CandidateLicenceStatesModel } from '../../../api/models/candidate-licence-states-model';
import { CandidateCredentialStatusConstants } from '../../../api/models/candidate-credential-status-constants';
import { CredentialCategoryConstants } from '../../../api/models/credential-category-constants';
import { CredentialExpiryStateConstants } from '../../../api/models/credential-expiry-state-constants';
import { CredentialUploadSourceConstants } from '../../../api/models/credential-upload-source-constants';
import { ToastService } from '../../../shared/notifications/toast.service';
import { CandidateCredentialService } from '../candidate-credential.service';
import { CandidateCredentialsComponent, credentialChip } from './candidate-credentials';

const cred = (over: Partial<CandidateCredentialModel> = {}): CandidateCredentialModel => ({
  id: 'k1',
  category: CredentialCategoryConstants.Certification,
  contentType: 'application/pdf',
  createdAt: '2026-09-01T10:00:00Z',
  credentialTypeId: 't1',
  daysUntilExpiry: 200,
  expiresOn: '2027-04-20',
  expiryState: CredentialExpiryStateConstants.Valid,
  fileName: 'bls.pdf',
  number: null,
  issuingState: null,
  sizeBytes: 2048,
  status: CandidateCredentialStatusConstants.Submitted,
  typeName: 'BLS',
  updatedAt: '2026-09-01T10:00:00Z',
  uploadedVia: CredentialUploadSourceConstants.Mobile,
  ...over,
});

describe('credentialChip', () => {
  it('lets an expiry problem outrank the review status, and Rejected outrank everything', () => {
    const v = CandidateCredentialStatusConstants.Verified;
    expect(credentialChip({ status: v, expiryState: CredentialExpiryStateConstants.Valid })).toBe('Verified');
    expect(credentialChip({ status: v, expiryState: CredentialExpiryStateConstants.NoExpiry })).toBe('Verified');
    expect(credentialChip({ status: v, expiryState: CredentialExpiryStateConstants.Expiring })).toBe('Expiring');
    expect(credentialChip({ status: v, expiryState: CredentialExpiryStateConstants.Expired })).toBe('Expired');
    expect(credentialChip({ status: CandidateCredentialStatusConstants.Submitted, expiryState: CredentialExpiryStateConstants.Valid })).toBe('Submitted');
    expect(credentialChip({ status: CandidateCredentialStatusConstants.Rejected, expiryState: CredentialExpiryStateConstants.Expired })).toBe('Rejected');
  });
});

describe('CandidateCredentialsComponent', () => {
  const svc = {
    list: vi.fn<(id: string) => Observable<CandidateCredentialModel[]>>(),
    file: vi.fn<(id: string, k: string) => Observable<Blob>>(),
    verify: vi.fn<(id: string, k: string) => Observable<CandidateCredentialModel>>(),
    reject: vi.fn<(id: string, k: string, r: string) => Observable<CandidateCredentialModel>>(),
    licenceStates: vi.fn<(id: string) => Observable<CandidateLicenceStatesModel>>(),
  };
  const noLicences = (): CandidateLicenceStatesModel => ({ asOf: '2026-10-03', candidateId: 'c1', compactListSource: 'https://www.nursecompact.com/', compactListVerified: false, compactListWrittenOn: '2026-10-03', compacts: [], states: [] });
  const toast = { success: vi.fn(), error: vi.fn() };
  let canEdit = true;
  let fixture: ComponentFixture<CandidateCredentialsComponent>;

  const el = () => fixture.nativeElement as HTMLElement;
  const button = (label: string) => Array.from(el().querySelectorAll('button')).find((b) => b.textContent?.trim() === label) as HTMLButtonElement | undefined;

  function create() {
    TestBed.configureTestingModule({
      imports: [CandidateCredentialsComponent],
      providers: [
        { provide: HelpPreferencesService, useValue: { hintsEnabled: signal(true) } },
        { provide: CandidateCredentialService, useValue: svc },
        { provide: ToastService, useValue: toast },
        { provide: AuthService, useValue: { hasPermission: (p: Permission) => canEdit && p === Permission.EditCandidates } },
      ],
    });
    fixture = TestBed.createComponent(CandidateCredentialsComponent);
    fixture.componentRef.setInput('candidateId', 'c1');
    fixture.detectChanges();
    return fixture.componentInstance;
  }

  beforeEach(() => {
    Object.values(svc).forEach((f) => f.mockReset());
    toast.success.mockReset();
    toast.error.mockReset();
    canEdit = true;
    svc.list.mockReturnValue(of([cred()]));
    svc.licenceStates.mockReturnValue(of(noLicences()));
  });

  it('lists the wallet with a status chip, the expiry and the file', () => {
    svc.list.mockReturnValue(of([cred({ number: 'RN-1', issuingState: 'TX' }), cred({ id: 'k2', typeName: 'TB test', status: CandidateCredentialStatusConstants.Verified, expiryState: CredentialExpiryStateConstants.Expiring, daysUntilExpiry: 5 })]));
    create();

    const chips = Array.from(el().querySelectorAll('.credentials__chip')).map((c) => c.textContent?.trim());
    expect(chips).toEqual(['Submitted', 'Expiring']);
    expect(el().textContent).toContain('RN-1');
    expect(el().textContent).toContain('bls.pdf');
    expect(el().textContent).toContain('in 5 days');
    expect(svc.list).toHaveBeenCalledWith('c1');
  });

  it('says so when the wallet is empty, and offers a retry when loading fails', () => {
    svc.list.mockReturnValue(of([]));
    create();
    expect(el().textContent).toContain('No documents yet.');

    svc.list.mockReturnValue(throwError(() => ({ status: 500 })));
    fixture.componentInstance.load();
    fixture.detectChanges();
    expect(el().querySelector('[role="alert"]')?.textContent).toContain("Couldn't load the documents.");
    svc.list.mockReturnValue(of([cred()]));
    button('Try again')!.click();
    fixture.detectChanges();
    expect(el().textContent).toContain('BLS');
  });

  it('verifies a document and shows the new status', () => {
    svc.verify.mockReturnValue(of(cred({ status: CandidateCredentialStatusConstants.Verified, reviewedAt: '2026-10-01T10:00:00Z', reviewedByName: 'Jane Doe' })));
    create();

    button('Verify')!.click();
    fixture.detectChanges();

    expect(svc.verify).toHaveBeenCalledWith('c1', 'k1');
    expect(el().querySelector('.credentials__chip')?.textContent?.trim()).toBe('Verified');
    expect(el().textContent).toContain('by Jane Doe');
    expect(button('Verify')).toBeUndefined();
    expect(toast.success).toHaveBeenCalled();
  });

  it('shows the licence map above the wallet and reloads it after a verify, because verifying a licence changes which states count', () => {
    svc.verify.mockReturnValue(of(cred({ status: CandidateCredentialStatusConstants.Verified })));
    create();
    expect(el().querySelector('app-candidate-licence-map')).not.toBeNull();
    expect(svc.licenceStates).toHaveBeenCalledTimes(1);
    expect(svc.licenceStates).toHaveBeenCalledWith('c1');

    button('Verify')!.click();
    fixture.detectChanges();

    expect(svc.licenceStates).toHaveBeenCalledTimes(2);
  });

  it('rejects only with a reason, then shows it', () => {
    svc.reject.mockReturnValue(of(cred({ status: CandidateCredentialStatusConstants.Rejected, rejectionReason: 'Photo is blurry' })));
    const c = create();

    button('Reject')!.click();
    fixture.detectChanges();
    expect(button('Send back')!.disabled).toBe(true);
    c.reason.set('  ');
    fixture.detectChanges();
    expect(button('Send back')!.disabled).toBe(true);

    c.reason.set('Photo is blurry');
    fixture.detectChanges();
    button('Send back')!.click();
    fixture.detectChanges();

    expect(svc.reject).toHaveBeenCalledWith('c1', 'k1', 'Photo is blurry');
    expect(el().textContent).toContain('Photo is blurry');
    expect(el().querySelector('.credentials__chip')?.textContent?.trim()).toBe('Rejected');
    expect(c.rejectingId()).toBeNull();
  });

  it('cancelling the reject form discards the typed reason', () => {
    const c = create();
    button('Reject')!.click();
    c.reason.set('x');
    c.cancelReject();
    fixture.detectChanges();
    expect(c.reason()).toBe('');
    expect(button('Send back')).toBeUndefined();
  });

  it('hides verify and reject without EditCandidates but still lets staff view the file', () => {
    canEdit = false;
    create();
    expect(button('Verify')).toBeUndefined();
    expect(button('Reject')).toBeUndefined();
    expect(button('View file')).toBeDefined();
  });

  it('toasts the server message when a review fails, and leaves the row as it was', () => {
    svc.verify.mockReturnValue(throwError(() => ({ status: 403 })));
    create();
    button('Verify')!.click();
    fixture.detectChanges();
    expect(toast.error).toHaveBeenCalled();
    expect(el().querySelector('.credentials__chip')?.textContent?.trim()).toBe('Submitted');
    expect(button('Verify')!.disabled).toBe(false);
  });

  it('opens the file from an authenticated blob', () => {
    const created = vi.fn(() => 'blob:x');
    const revoked = vi.fn();
    vi.stubGlobal('URL', Object.assign(URL, { createObjectURL: created, revokeObjectURL: revoked }));
    vi.useFakeTimers();
    svc.file.mockReturnValue(of(new Blob(['x'])));
    create();

    button('View file')!.click();

    expect(svc.file).toHaveBeenCalledWith('c1', 'k1');
    expect(created).toHaveBeenCalled();
    vi.advanceTimersByTime(60_000);
    expect(revoked).toHaveBeenCalledWith('blob:x');
    vi.useRealTimers();
    vi.unstubAllGlobals();
  });

  it('labels the days left', () => {
    const c = create();
    expect(c.daysLabel(cred({ daysUntilExpiry: 0 }))).toBe('expires today');
    expect(c.daysLabel(cred({ daysUntilExpiry: 1 }))).toBe('in 1 day');
    expect(c.daysLabel(cred({ daysUntilExpiry: -3 }))).toBe('expired 3 days ago');
    expect(c.daysLabel(cred({ daysUntilExpiry: null }))).toBe('');
    expect(c.sizeLabel(500)).toBe('1 KB');
    expect(c.sizeLabel(3 * 1024 * 1024)).toBe('3.0 MB');
  });
});
