import { HttpErrorResponse } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { Observable, of, throwError } from 'rxjs';
import { Candidate } from '../../../shared/models/candidate';
import { CandidateService } from '../../../shared/services/candidate.service';
import { ReferCandidateComponent } from './refer-candidate';

describe('ReferCandidateComponent', () => {
  const refer = vi.fn<(p: unknown) => Observable<Candidate>>();
  const referred: Candidate = { id: 'c1', firstName: 'Ann', lastName: 'Lee', tags: [], hasHomePoint: false };

  function create() {
    TestBed.configureTestingModule({
      imports: [ReferCandidateComponent],
      providers: [{ provide: CandidateService, useValue: { refer } }],
    });
    const fixture = TestBed.createComponent(ReferCandidateComponent);
    fixture.detectChanges();
    return fixture.componentInstance;
  }

  beforeEach(() => refer.mockReset());

  it('requires first and last name only', () => {
    const c = create();
    expect(c.form.invalid).toBe(true);
    c.form.patchValue({ firstName: 'Ann', lastName: 'Lee' });
    expect(c.form.valid).toBe(true);
  });

  it('does not submit an invalid form', () => {
    const c = create();
    c.submit();
    expect(refer).not.toHaveBeenCalled();
    expect(c.form.controls.firstName.touched).toBe(true);
  });

  it('omits blank optional fields from the payload', () => {
    refer.mockReturnValue(of(referred));
    const c = create();
    c.form.patchValue({ firstName: 'Ann', lastName: 'Lee' });
    c.submit();
    expect(refer).toHaveBeenCalledWith({
      firstName: 'Ann',
      lastName: 'Lee',
      email: undefined,
      phone: undefined,
      note: undefined,
    });
    expect(c.referred()).toEqual(referred);
    expect(c.submitting()).toBe(false);
  });

  it('sends optional fields when provided', () => {
    refer.mockReturnValue(of(referred));
    const c = create();
    c.form.setValue({ firstName: 'Ann', lastName: 'Lee', email: 'a@l.io', phone: '555', note: 'great' });
    c.submit();
    expect(refer).toHaveBeenCalledWith({
      firstName: 'Ann',
      lastName: 'Lee',
      email: 'a@l.io',
      phone: '555',
      note: 'great',
    });
  });

  it('surfaces the server message on failure', () => {
    refer.mockReturnValue(throwError(() => new HttpErrorResponse({ status: 400, error: { message: 'Duplicate' } })));
    const c = create();
    c.form.patchValue({ firstName: 'Ann', lastName: 'Lee' });
    c.submit();
    expect(c.errorMessage()).toBe('Duplicate');
    expect(c.referred()).toBeNull();
    expect(c.submitting()).toBe(false);
  });

  it('falls back to a generic message when the server gives none', () => {
    refer.mockReturnValue(throwError(() => new HttpErrorResponse({ status: 500 })));
    const c = create();
    c.form.patchValue({ firstName: 'Ann', lastName: 'Lee' });
    c.submit();
    expect(c.errorMessage()).toBe("Couldn't submit this referral. Please try again.");
  });

  it('referAnother clears the success state and resets the form', () => {
    refer.mockReturnValue(of(referred));
    const c = create();
    c.form.setValue({ firstName: 'Ann', lastName: 'Lee', email: 'a@l.io', phone: '', note: '' });
    c.submit();
    c.referAnother();
    expect(c.referred()).toBeNull();
    expect(c.form.getRawValue()).toEqual({ firstName: '', lastName: '', email: '', phone: '', note: '' });
  });
});
