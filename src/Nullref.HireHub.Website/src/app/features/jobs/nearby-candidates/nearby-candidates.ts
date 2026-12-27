import { Component, OnInit, computed, inject, input, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { NearbyCandidatesModel } from '../../../api/models/nearby-candidates-model';
import { HintComponent } from '../../../shared/components/hint/hint';
import { SkeletonComponent } from '../../../shared/components/skeleton/skeleton';
import { UsMapComponent } from '../../../shared/components/us-map/us-map';
import { JobService } from '../../../shared/services/job.service';
import { NEARBY_DEFAULT_RADIUS, NEARBY_RADII, buildNearbyView } from './nearby-candidates-model';

let nextNearbyId = 0;

/**
 * Chunk 68c: "Nearby candidates" in the job Summary dialog. Chips pick the radius (25 / 50 / 100 / 250 miles, `aria-pressed`); the answer is a sentence, a table of the nearest 25 (name links to the profile, "about N mi", Local and
 * "Already applied" in words) and a small outline map of the ZIP centres. Distances are straight lines between ZIP centres, so they are always "about". Shown only to a viewer who has ViewCandidates (the dialog decides). A failed load
 * hides the whole section: it is a side question and must not get in the way of the summary. An answer for an older radius that arrives late is dropped.
 */
@Component({
  selector: 'app-nearby-candidates',
  standalone: true,
  imports: [RouterLink, HintComponent, SkeletonComponent, UsMapComponent],
  templateUrl: './nearby-candidates.html',
  styleUrl: './nearby-candidates.scss',
})
export class NearbyCandidatesComponent implements OnInit {
  private readonly jobs = inject(JobService);
  readonly uid = `nc${nextNearbyId++}`;

  readonly jobId = input.required<string>();
  /** The job's facility, for the "See all on the candidate list" link; without it the link is left out. */
  readonly facilityId = input<string | null>(null);

  readonly radii = NEARBY_RADII;
  readonly radius = signal(NEARBY_DEFAULT_RADIUS);
  readonly loading = signal(true);
  readonly failed = signal(false);
  readonly data = signal<NearbyCandidatesModel | null>(null);

  private requestId = 0;

  readonly view = computed(() => {
    const d = this.data();
    return d ? buildNearbyView(d, this.radius()) : null;
  });
  readonly listQuery = computed(() => ({ nearFacilityId: this.facilityId(), withinMiles: this.radius() }));

  ngOnInit(): void {
    this.load();
  }

  pick(miles: number): void {
    if (miles === this.radius()) return;
    this.radius.set(miles);
    this.load();
  }

  load(): void {
    const id = ++this.requestId;
    const miles = this.radius();
    this.loading.set(true);
    this.failed.set(false);
    this.jobs.nearbyCandidates(this.jobId(), miles).subscribe({
      next: (d) => {
        if (id !== this.requestId) return; // a newer radius was asked for meanwhile
        this.data.set(d);
        this.loading.set(false);
      },
      error: () => {
        if (id !== this.requestId) return;
        this.data.set(null);
        this.failed.set(true);
        this.loading.set(false);
      },
    });
  }
}
