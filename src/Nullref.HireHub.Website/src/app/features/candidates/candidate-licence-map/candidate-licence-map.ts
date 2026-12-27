import { Component, Input, OnInit, computed, inject, signal } from '@angular/core';
import { CandidateLicenceStatesModel } from '../../../api/models/candidate-licence-states-model';
import { LicenceKindConstants } from '../../../api/models/licence-kind-constants';
import { SkeletonListComponent } from '../../../shared/components/skeleton/skeleton-list';
import { HintComponent } from '../../../shared/components/hint/hint';
import { UsMapComponent } from '../../../shared/components/us-map/us-map';
import { buildLicenceMap, describeCompact, formatMapDate } from '../../../shared/components/us-state-map/us-state-map-model';
import { CandidateCredentialService } from '../candidate-credential.service';

/**
 * Chunk 53c: the "Licensed in" display on the candidate profile: a tile-grid US map of the states the candidate can work in, from their VERIFIED licences (a compact licence covers its member states, an expired licence is drawn
 * as an outline and does not count). Read-only. When a compact licence is on file, a note says where the member list came from and that it has not been re-checked against the NCSBN site (the server sends that flag, so the
 * note disappears the day the list is verified).
 */
@Component({
  selector: 'app-candidate-licence-map',
  standalone: true,
  imports: [HintComponent, SkeletonListComponent, UsMapComponent],
  templateUrl: './candidate-licence-map.html',
  styleUrl: './candidate-licence-map.scss',
})
export class CandidateLicenceMapComponent implements OnInit {
  private readonly service = inject(CandidateCredentialService);

  @Input({ required: true }) candidateId!: string;

  readonly loading = signal(true);
  readonly failed = signal(false);
  readonly data = signal<CandidateLicenceStatesModel | null>(null);

  readonly layout = computed(() => buildLicenceMap(this.data()?.states ?? []));

  /** True when a compact licence or privilege is on the map, so the provenance note applies. */
  readonly hasCompact = computed(() => (this.data()?.states ?? []).some((s) => s.kind === LicenceKindConstants.Compact || s.kind === LicenceKindConstants.CompactPrivilege));

  /**
   * Chunk 66b: one line per compact behind a state on the map (the server sends all five, in order; only those that touch this person are listed): what it is, when its list was written, and whether it was checked against its
   * source ("checked against its source on 3 Oct 2026" or "not yet checked against its source"). Empty when an older server sends no `compacts`; the NLC-only sentence below is then used.
   */
  readonly compactNotes = computed(() => {
    const d = this.data();
    const used = new Set((d?.states ?? []).map((s) => s.compactKey).filter((k): k is string => !!k));
    return (d?.compacts ?? [])
      .filter((c) => used.has(c.key))
      .map((c) => ({ key: c.key, text: describeCompact(c), verified: c.verified }));
  });

  readonly provenance = computed(() => {
    const d = this.data();
    if (!d || d.compactListVerified) return '';
    return `The list of compact (NLC) member states was written on ${formatMapDate(d.compactListWrittenOn)} and has not yet been checked against ${d.compactListSource}. Confirm a state with the board of nursing before placing.`;
  });

  ngOnInit(): void {
    this.load();
  }

  /** Reloads quietly (no skeleton) when a document was just verified or rejected. */
  load(quiet = false): void {
    if (!quiet) this.loading.set(true);
    this.failed.set(false);
    this.service.licenceStates(this.candidateId).subscribe({
      next: (d) => {
        this.data.set(d);
        this.loading.set(false);
      },
      error: () => {
        this.failed.set(true);
        this.loading.set(false);
      },
    });
  }
}
