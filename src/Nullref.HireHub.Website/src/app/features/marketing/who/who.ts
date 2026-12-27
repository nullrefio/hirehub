import { Component } from '@angular/core';
import { RouterLink } from '@angular/router';
import { CtaBandComponent } from '../shared/cta-band';
import { WhoLoopComponent } from './who-loop';
import { WhoSegmentsComponent } from './who-segments';

/**
 * '/who-its-for' -- target customers (FEATURES.md's 2026-09-21 SMB decision) and the kinds of
 * people who use a tenant day to day. The segment tabs and the "everyone in the loop" rail live
 * in WhoSegmentsComponent / WhoLoopComponent (split to keep each under the style budget). The
 * healthcare segment mirrors the Cedar Grove Health demo tenant (clinical scorecards).
 *
 * NOT claimed: pricing or seats, AI scoring, agency portals, named integrations, certifications.
 */
@Component({
  selector: 'app-who',
  standalone: true,
  imports: [RouterLink, CtaBandComponent, WhoSegmentsComponent, WhoLoopComponent],
  templateUrl: './who.html',
  styleUrl: './who.scss',
})
export class WhoComponent {
  readonly notFor: string[] = [
    'You need a portal for external recruiting agencies to submit candidates.',
    'You want AI to score or rank applicants automatically.',
    'You are hiring thousands of people a year and need a dedicated implementation team.',
  ];
}
