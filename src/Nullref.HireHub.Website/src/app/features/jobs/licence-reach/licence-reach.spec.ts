import { signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { Observable, of, throwError } from 'rxjs';
import { CompactModelConstants } from '../../../api/models/compact-model-constants';
import { LicenceReachModel } from '../../../api/models/licence-reach-model';
import { JobService } from '../../../shared/services/job.service';
import { HelpPreferencesService } from '../../../shared/tours/help-preferences.service';
import { reachFixture } from './licence-reach-fixtures';
import { LicenceReachComponent } from './licence-reach';

describe('LicenceReachComponent', () => {
  const licenceReach = vi.fn<(id: string) => Observable<LicenceReachModel>>();
  let fixture: ComponentFixture<LicenceReachComponent>;
  const el = () => fixture.nativeElement as HTMLElement;
  const byId = (id: string) => el().querySelector(`[data-testid="${id}"]`) as HTMLElement | null;

  async function create() {
    TestBed.configureTestingModule({
      imports: [LicenceReachComponent],
      providers: [provideRouter([]), { provide: JobService, useValue: { licenceReach } }, { provide: HelpPreferencesService, useValue: { hintsEnabled: signal(true) } }],
    });
    fixture = TestBed.createComponent(LicenceReachComponent);
    fixture.componentRef.setInput('jobId', 'j1');
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
  }

  beforeEach(() => licenceReach.mockReset());

  it('loads the reach for the job and shows the sentence, four named segments with count and share, and a table', async () => {
    licenceReach.mockReturnValue(of(reachFixture()));
    await create();
    expect(licenceReach).toHaveBeenCalledWith('j1');
    expect(byId('lr-sentence')?.textContent).toContain('Of 7 Med/Surg candidates, 2 are licensed in OR now');
    expect(byId('lr-sentence')?.getAttribute('aria-live')).toBe('polite');
    const keys = Array.from(el().querySelectorAll('[data-testid="lr-segments"] li')).map((li) => li.textContent?.replace(/\s+/g, ' ').trim());
    expect(keys.length).toBe(4);
    expect(keys[0]).toContain('Licensed now');
    expect(keys[0]).toContain('2 (29%)');
    expect(keys[1]).toContain('Compact privilege');
    expect(keys[3]).toContain('Needs a new licence');
    const rows = Array.from(el().querySelectorAll('[data-testid="lr-table"] tbody tr')).map((r) => Array.from(r.children).map((c) => c.textContent?.trim()).join('|'));
    expect(rows[2]).toBe('Expired, renewable|1|14%');
    // each bar segment carries a pattern class, not colour alone
    expect(el().querySelector('[data-segment="compact-privilege"]')?.className).toContain('lr__seg--grid');
    expect(el().querySelector('[data-segment="needs-new-licence"]')?.className).toContain('lr__seg--dots');
  });

  it('expands and collapses a segment by keyboard-activatable button, with aria-expanded, and links names to the candidate', async () => {
    licenceReach.mockReturnValue(of(reachFixture()));
    await create();
    const toggle = byId('lr-toggle-licensed-now') as HTMLButtonElement;
    expect(toggle.tagName).toBe('BUTTON');
    expect(toggle.getAttribute('aria-expanded')).toBe('false');
    expect(byId('lr-panel-licensed-now')).toBeNull();

    toggle.click();
    fixture.detectChanges();
    expect(toggle.getAttribute('aria-expanded')).toBe('true');
    expect(toggle.getAttribute('aria-controls')).toBe(byId('lr-panel-licensed-now')?.id);
    const links = Array.from(byId('lr-panel-licensed-now')!.querySelectorAll('a'));
    expect(links.map((a) => a.textContent?.trim())).toEqual(['Ada Lovelace', 'Grace Hopper']);
    expect(links[0].getAttribute('href')).toBe('/candidates/c1');
    expect(byId('lr-panel-licensed-now')?.textContent).toContain('Oregon licence, valid until 3 Oct 2027');
    // only the person already on the job gets the chip
    expect(byId('lr-panel-licensed-now')?.querySelectorAll('[data-testid="lr-on-job"]').length).toBe(1);

    toggle.click();
    fixture.detectChanges();
    expect(toggle.getAttribute('aria-expanded')).toBe('false');
    expect(byId('lr-panel-licensed-now')).toBeNull();
  });

  it('can have two segments open at once, and disables an empty one', async () => {
    const f = reachFixture();
    f.buckets[2] = { ...f.buckets[2], count: 0, candidates: [] };
    licenceReach.mockReturnValue(of(f));
    await create();
    expect((byId('lr-toggle-expired-renewable') as HTMLButtonElement).disabled).toBe(true);
    byId('lr-toggle-licensed-now')!.click();
    byId('lr-toggle-compact-privilege')!.click();
    fixture.detectChanges();
    expect(byId('lr-panel-licensed-now')).not.toBeNull();
    expect(byId('lr-panel-compact-privilege')).not.toBeNull();
  });

  it('says "showing the first" when a list was capped', async () => {
    const f = reachFixture();
    f.buckets[3] = { ...f.buckets[3], count: 240, truncated: true };
    licenceReach.mockReturnValue(of(f));
    await create();
    byId('lr-toggle-needs-new-licence')!.click();
    fixture.detectChanges();
    expect(byId('lr-truncated')?.textContent).toContain('Showing the first 3 of 240');
  });

  it('shows only the message, no bar, for a job with no US state', async () => {
    licenceReach.mockReturnValue(of(reachFixture({ jobState: null, buckets: [], total: 0, message: "This job's location has no US state, so licence reach can't be worked out." })));
    await create();
    expect(byId('lr-no-state')?.textContent).toContain('no US state');
    expect(byId('lr-bar')).toBeNull();
    expect(byId('lr-segments')).toBeNull();
  });

  it('lists the compacts behind the reach and whether each was checked against its source', async () => {
    licenceReach.mockReturnValue(
      of(reachFixture({ compacts: [{ key: 'PT', name: 'PT Compact', model: CompactModelConstants.Privilege, writtenOn: '2026-10-29', verified: false, verifiedOn: null, sourceUrl: 'https://ptcompact.org/compact-map/' }] })),
    );
    await create();
    const note = byId('lr-provenance-item')?.textContent ?? '';
    expect(note).toContain('PT Compact');
    expect(note).toContain('not yet checked against its source');
    expect(note).toContain('https://ptcompact.org/compact-map/');
  });

  it('offers a retry when the reach cannot be loaded', async () => {
    licenceReach.mockReturnValueOnce(throwError(() => ({ status: 500 })));
    await create();
    expect(byId('lr-error')?.getAttribute('role')).toBe('alert');
    licenceReach.mockReturnValue(of(reachFixture()));
    byId('lr-retry')!.click();
    fixture.detectChanges();
    expect(byId('lr-sentence')).not.toBeNull();
  });
});
