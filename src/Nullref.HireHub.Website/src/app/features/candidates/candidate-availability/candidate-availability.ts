import { DatePipe } from '@angular/common';
import { Component, Input, OnInit, inject, signal } from '@angular/core';
import { CandidateAvailabilityModel } from '../../../api/models/candidate-availability-model';
import { SkeletonListComponent } from '../../../shared/components/skeleton/skeleton-list';
import { CandidateAvailabilityService } from '../candidate-availability.service';

/** One-line text for the pay floor, e.g. "$60 / hour"; null when none was given. */
export function rateText(a: Pick<CandidateAvailabilityModel, 'minRate' | 'ratePeriod'>): string | null {
  if (a.minRate === null || a.minRate === undefined) {
    return null;
  }
  const period = a.ratePeriod ? ` / ${{ Hourly: 'hour', Daily: 'day', Weekly: 'week', Annual: 'year' }[a.ratePeriod] ?? a.ratePeriod.toLowerCase()}` : '';
  return `${a.minRate}${period}`;
}

/** Assignment length, e.g. "13-26 weeks", "At least 8 weeks", "Up to 13 weeks"; null when neither bound was given. */
export function weeksText(a: Pick<CandidateAvailabilityModel, 'minWeeks' | 'maxWeeks'>): string | null {
  const min = a.minWeeks ?? null;
  const max = a.maxWeeks ?? null;
  if (min !== null && max !== null) {
    return min === max ? `${min} weeks` : `${min}-${max} weeks`;
  }
  if (min !== null) {
    return `At least ${min} weeks`;
  }
  return max !== null ? `Up to ${max} weeks` : null;
}

/**
 * The "Availability" tab of the candidate profile: read-only. It shows what the candidate told us in the mobile app (when they can
 * start, preferred states, shift, assignment length, pay floor, specialties, travel) and when they last said it is still right,
 * flagged when that is more than 30 days ago. A candidate who never filled it in gets an empty state.
 */
@Component({
  selector: 'app-candidate-availability',
  standalone: true,
  imports: [DatePipe, SkeletonListComponent],
  templateUrl: './candidate-availability.html',
  styleUrl: './candidate-availability.scss',
})
export class CandidateAvailabilityComponent implements OnInit {
  private readonly service = inject(CandidateAvailabilityService);

  @Input({ required: true }) candidateId!: string;

  readonly loading = signal(true);
  readonly failed = signal(false);
  readonly availability = signal<CandidateAvailabilityModel | null>(null);

  readonly rateText = rateText;
  readonly weeksText = weeksText;

  ngOnInit(): void {
    this.service.get(this.candidateId).subscribe({
      next: (a) => {
        this.availability.set(a);
        this.loading.set(false);
      },
      error: () => {
        this.failed.set(true);
        this.loading.set(false);
      },
    });
  }
}
