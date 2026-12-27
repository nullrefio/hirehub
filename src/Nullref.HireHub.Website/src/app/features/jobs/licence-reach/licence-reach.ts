import { Component, OnInit, computed, inject, input, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { LicenceReachBucketConstants } from '../../../api/models/licence-reach-bucket-constants';
import { LicenceReachModel } from '../../../api/models/licence-reach-model';
import { HintComponent } from '../../../shared/components/hint/hint';
import { SkeletonComponent } from '../../../shared/components/skeleton/skeleton';
import { describeCompact } from '../../../shared/components/us-state-map/us-state-map-model';
import { JobService } from '../../../shared/services/job.service';
import { ReachSegment, buildLicenceReach } from './licence-reach-model';

let nextReachId = 0;

/**
 * Chunk 66b: licence reach on a job. A horizontal bar of four segments (licensed now, compact privilege, expired but renewable, would need a new licence) over the candidates whose specialty matches the job's, with a sentence, a
 * table, and an inline list of people behind each segment. Each segment is a real button (`aria-expanded`), so it works by keyboard; names link to the candidate. Shown only to a viewer who has ViewCandidates (the dialog decides),
 * because the list names people. A job with no US state gets the server's message instead of a bar.
 */
@Component({
  selector: 'app-licence-reach',
  standalone: true,
  imports: [RouterLink, HintComponent, SkeletonComponent],
  templateUrl: './licence-reach.html',
  styleUrl: './licence-reach.scss',
})
export class LicenceReachComponent implements OnInit {
  private readonly jobs = inject(JobService);
  readonly uid = `lr${nextReachId++}`;

  readonly jobId = input.required<string>();

  readonly loading = signal(true);
  readonly failed = signal(false);
  readonly data = signal<LicenceReachModel | null>(null);
  /** Buckets whose list is open. */
  readonly open = signal<ReadonlySet<LicenceReachBucketConstants>>(new Set());

  readonly view = computed(() => {
    const d = this.data();
    return d ? buildLicenceReach(d) : null;
  });
  /** Segments that take room in the bar (a zero segment has no width but still has its button). */
  readonly barSegments = computed(() => (this.view()?.segments ?? []).filter((s) => s.count > 0));
  /** Provenance lines for the compacts behind someone's entry for this state. */
  readonly compactNotes = computed(() => (this.data()?.compacts ?? []).map((c) => ({ key: c.key, text: describeCompact(c), verified: c.verified })));

  ngOnInit(): void {
    this.load();
  }

  load(): void {
    this.loading.set(true);
    this.failed.set(false);
    this.jobs.licenceReach(this.jobId()).subscribe({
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

  isOpen(s: ReachSegment): boolean {
    return this.open().has(s.bucket);
  }

  toggle(s: ReachSegment): void {
    const next = new Set(this.open());
    if (!next.delete(s.bucket)) next.add(s.bucket);
    this.open.set(next);
  }

  panelId(s: ReachSegment): string {
    return `${this.uid}-${s.key}`;
  }
}
