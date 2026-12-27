import { ComponentFixture, TestBed } from '@angular/core/testing';
import { of, throwError } from 'rxjs';
import { CredentialCategoryConstants } from '../../../../api/models/credential-category-constants';
import { CredentialTypeModel } from '../../../../api/models/credential-type-model';
import { CredentialTypeRoleConstants as Role } from '../../../../api/models/credential-type-role-constants';
import { CredentialTypeService } from '../../../../api/services/credential-type.service';
import { FileCompletenessSetupComponent } from './file-completeness-setup';

const type = (id: string, name: string, over: Partial<CredentialTypeModel> = {}): CredentialTypeModel => ({
  id, name, category: CredentialCategoryConstants.Other, isActive: true, reminderDays: [], requiresExpiry: false, requiresIssuingState: false, requiresNumber: false, ...over,
});

describe('FileCompletenessSetupComponent (Chunk 70)', () => {
  let fixture: ComponentFixture<FileCompletenessSetupComponent>;
  let items: CredentialTypeModel[];
  let list: ReturnType<typeof vi.fn>;
  let post: ReturnType<typeof vi.fn>;
  let put: ReturnType<typeof vi.fn>;
  const el = () => fixture.nativeElement as HTMLElement;
  const q = (id: string) => el().querySelector(`[data-testid="${id}"]`) as HTMLElement | null;
  const box = (role: Role, id: string) => q(`fcs-type-${role}-${id}`) as HTMLInputElement;

  async function create(needsSetup = false) {
    TestBed.configureTestingModule({ imports: [FileCompletenessSetupComponent], providers: [{ provide: CredentialTypeService, useValue: { apiV1CredentialTypesGet: list, apiV1CredentialTypesPost: post, apiV1CredentialTypesIdRolePut: put } }] });
    fixture = TestBed.createComponent(FileCompletenessSetupComponent);
    fixture.componentRef.setInput('needsSetup', needsSetup);
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
    return fixture.componentInstance;
  }

  beforeEach(() => {
    items = [type('bls', 'BLS'), type('bg1', 'State check', { role: Role.BackgroundCheck }), type('old', 'Old checklist', { isActive: false })];
    list = vi.fn(() => of({ items }));
    post = vi.fn((p: { body: { name: string } }) => of(type('new', p.body.name)));
    put = vi.fn((p: { id: string; body: { role: Role | null } }) => of(type(p.id, 'x', { role: p.body.role })));
  });

  it('asks for every type, retired ones included, and starts open only when setup is needed', async () => {
    await create(true);
    expect(list).toHaveBeenCalledWith({ includeInactive: true });
    expect((el().querySelector('details') as HTMLDetailsElement).open).toBe(true);
    expect(box(Role.BackgroundCheck, 'bg1').checked).toBe(true);
    expect(q('fcs-role-Competency')?.textContent).toContain('Old checklist');
    expect(q('fcs-role-Competency')?.textContent).toContain('(retired)');
  });

  it('is closed when nothing is missing', async () => {
    await create(false);
    expect((el().querySelector('details') as HTMLDetailsElement).open).toBe(false);
  });

  it('does not offer a type that holds the other role, and says so', async () => {
    await create();
    expect(q('fcs-type-Competency-bg1')).toBeNull();
    expect(q('fcs-role-Competency')?.textContent).toContain('Already used for the other role: State check');
  });

  it('saves one role PUT per change, setting and clearing', async () => {
    const c = await create();
    expect((q('fcs-save') as HTMLButtonElement).disabled).toBe(true);
    c.toggle(Role.Competency, 'old', true);
    c.toggle(Role.BackgroundCheck, 'bg1', false);
    c.toggle(Role.BackgroundCheck, 'bls', true);
    fixture.detectChanges();
    const changed = vi.fn();
    c.changed.subscribe(changed);
    await c.save();
    expect(put).toHaveBeenCalledTimes(3);
    expect(put).toHaveBeenCalledWith({ id: 'old', body: { role: Role.Competency } });
    expect(put).toHaveBeenCalledWith({ id: 'bg1', body: { role: null } });
    expect(put).toHaveBeenCalledWith({ id: 'bls', body: { role: Role.BackgroundCheck } });
    expect(changed).toHaveBeenCalledTimes(1);
    expect(c.saved()).toBe(true);
  });

  it('offers to create the default type for an empty role, then gives it the role', async () => {
    const c = await create(true);
    expect(q('fcs-create-BackgroundCheck')).toBeNull();
    expect(q('fcs-create-Competency')?.textContent).toContain('Create the "Skills checklist / competency" type');
    const changed = vi.fn();
    c.changed.subscribe(changed);
    q('fcs-create-Competency')!.click();
    await fixture.whenStable();
    expect(post).toHaveBeenCalledTimes(1);
    const body = post.mock.calls[0][0].body;
    expect(body).toMatchObject({ name: 'Skills checklist / competency', category: CredentialCategoryConstants.Certification, requiresExpiry: true, isActive: true });
    expect(put).toHaveBeenCalledWith({ id: 'new', body: { role: Role.Competency } });
    expect(changed).toHaveBeenCalledTimes(1);
  });

  it('shows an error and does not announce a change when a save fails', async () => {
    put.mockReturnValue(throwError(() => ({ status: 403 })));
    const c = await create();
    c.toggle(Role.Competency, 'bls', true);
    const changed = vi.fn();
    c.changed.subscribe(changed);
    await c.save();
    fixture.detectChanges();
    expect(q('fcs-error')?.textContent).toContain('could not be saved');
    expect(changed).not.toHaveBeenCalled();
    expect(c.saving()).toBe(false);
  });

  it('shows an error when the types cannot be loaded', async () => {
    list.mockReturnValue(throwError(() => ({ status: 500 })));
    await create();
    expect(q('fcs-error')?.textContent).toContain('could not be loaded');
  });
});
