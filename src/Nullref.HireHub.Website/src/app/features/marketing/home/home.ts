import { Component, inject, signal } from '@angular/core';
import { NgTemplateOutlet } from '@angular/common';
import { RouterLink } from '@angular/router';
import { AuthService } from '../../../core/auth/auth.service';
import { CtaBandComponent } from '../shared/cta-band';
import { MkIconComponent } from '../shared/mk-icon';
import { FunnelMockComponent } from '../shared/funnel-mock';
import { ProductPreviewComponent } from '../shared/product-preview';

/**
 * Hard-coded production URL (not relative) so the video also plays from a local dev server.
 * Uploaded by deploy-demo.bat to ~/hirehub/dist/demo/demo.mp4.
 */
const DEMO_VIDEO_URL = 'https://hirehub.cc/demo/demo.mp4';

interface Highlight {
  icon: string;
  /** Optional page this card links to. */
  link?: string;
  /** Bento tile width. */
  size: 'wide' | 'narrow' | 'half';
  /** Optional decorative snippet drawn under the copy. */
  deco?: 'stages' | 'history';
  title: string;
  body: string;
}

interface Step {
  title: string;
  body: string;
}

interface Audience {
  icon: string;
  title: string;
  body: string;
}

/**
 * Public landing page ('/'). Anonymous visitors get the full pitch; a signed-in user landing
 * here sees the same page with the header/CTA buttons swapped to "Open HireHub".
 *
 * Every product claim on this page maps to something built in ROADMAP.md Chunks 1-41.
 * Deliberately NOT claimed: Google/Outlook calendar sync (CalendarSyncService is a stated
 * no-op placeholder), posting to named job boards (only the generic XML feed exists), and
 * any AI screening (explicitly out of scope, FEATURES.md 2026-09-21 decisions).
 */
@Component({
  selector: 'app-home',
  standalone: true,
  imports: [NgTemplateOutlet, RouterLink, CtaBandComponent, MkIconComponent, ProductPreviewComponent, FunnelMockComponent],
  templateUrl: './home.html',
  styleUrl: './home.scss',
})
export class HomeComponent {
  readonly auth = inject(AuthService);

  readonly demoVideoUrl = DEMO_VIDEO_URL;
  readonly demoPoster = '/hirehub-demo-poster.jpg';
  /** Hides the front card once playback begins. */
  readonly videoStarted = signal(false);

  playVideo(video: HTMLVideoElement): void {
    this.videoStarted.set(true);
    void video.play().catch(() => this.videoStarted.set(false));
  }

  readonly steps: Step[] = [
    {
      title: 'Post the job',
      body: 'Publish to your own branded career site in minutes, with salary ranges on every posting and an XML feed for job aggregators.',
    },
    {
      title: 'Collect applications',
      body: 'A mobile-first application that takes under five minutes, autofills from the resume, and shows you which questions cost you applicants.',
    },
    {
      title: 'Move candidates forward',
      body: 'Drag candidates across your stages. Schedule interview panels, share interview kits and collect structured scorecards from every interviewer.',
    },
    {
      title: 'Hire, and close the loop',
      body: 'Send offers through approvals and e-signature. Everyone else gets a real answer, so no candidate is left wondering.',
    },
  ];

  readonly highlights: Highlight[] = [
    {
      icon: 'board',
      size: 'wide',
      deco: 'stages',
      title: 'A board your team already knows',
      body: 'If you have used a kanban tool, you already know HireHub. Candidates are cards, stages are columns, and moving forward is a drag.',
    },
    {
      icon: 'star',
      size: 'narrow',
      title: 'Structured, fairer interviews',
      body: 'Scorecards with focus attributes, interview kits per panel, and a clear record of who assessed what.',
    },
    {
      icon: 'heart',
      link: '/candidate-experience',
      size: 'narrow',
      title: 'No more ghosted candidates',
      body: 'A status portal for every applicant, rejection templates with real reasons, and a worklist of anyone waiting too long.',
    },
    {
      icon: 'chart',
      link: '/reporting',
      size: 'wide',
      deco: 'history',
      title: 'Reports on real history',
      body: 'Every stage move is recorded permanently, so funnel, source and drop-off reports reflect what actually happened.',
    },
    {
      icon: 'bolt',
      size: 'half',
      title: 'Automations and SLA alerts',
      body: 'When a candidate enters a stage, send the email, add the tag or notify the referrer. Get a digest when anyone stalls.',
    },
    {
      icon: 'shield',
      link: '/compliance',
      size: 'half',
      title: 'Compliance built in, not bolted on',
      body: 'An audit log that includes who viewed a record, demographic data kept apart from decisions, retention rules and legal holds.',
    },
  ];

  readonly audiences: Audience[] = [
    {
      icon: 'rocket',
      title: 'Startups and scale-ups',
      body: 'Hiring engineers, designers and sellers across several pipelines at once.',
    },
    {
      icon: 'health',
      title: 'Healthcare and clinics',
      body: 'Clinical scorecards, credential-heavy roles and careful record-keeping.',
    },
    {
      icon: 'building',
      title: 'Growing local businesses',
      body: 'Moving hiring out of inboxes and spreadsheets for the first time.',
    },
    {
      icon: 'users',
      title: 'Lean People teams',
      body: 'One or two recruiters supporting a whole company of hiring managers.',
    },
  ];
}
