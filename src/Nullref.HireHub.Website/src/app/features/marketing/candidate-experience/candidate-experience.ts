import { Component } from '@angular/core';
import { RouterLink } from '@angular/router';
import { CtaBandComponent } from '../shared/cta-band';
import { MkIconComponent } from '../shared/mk-icon';

interface OutcomeItem {
  icon: string;
  tag: string;
  title: string;
  body: string;
}

/**
 * '/candidate-experience' -- what candidates see. Maps to Chunk 7 (apply flow, resume-first
 * autofill, 25-question cap), 13 (status portal, ghosted worklist), 43/44 (candidate hub and
 * messaging), 10 (self-scheduling), 9 (rejection templates and reasons), 30 (offer-decline
 * reason) and 23 (pay transparency).
 *
 * Deliberately NOT claimed: calendar sync (self-scheduling picks from slots the team offers, it
 * does not read anyone's calendar), SMS notifications, or any AI. "Under five minutes" is the
 * design budget of the form, not a measured completion time.
 */
@Component({
  selector: 'app-candidate-experience',
  standalone: true,
  imports: [RouterLink, CtaBandComponent, MkIconComponent],
  templateUrl: './candidate-experience.html',
  styleUrl: './candidate-experience.scss',
})
export class CandidateExperienceComponent {
  readonly applyPoints = [
    'Upload a resume first and the form fills itself in from it (parsed autofill).',
    'Forms are capped at 25 questions.',
    'Designed for phones first, so nobody needs a laptop to apply.',
    'You see which question makes candidates quit, so you can fix it.',
  ];

  readonly outcomes: OutcomeItem[] = [
    {
      icon: 'mail',
      tag: 'Reason + template',
      title: 'Rejections give real reasons',
      body: 'Every rejection carries a reason from your own list and goes out from a template you wrote, so the message is respectful and consistent.',
    },
    {
      icon: 'clock',
      tag: 'Ghosted worklist',
      title: 'Nobody is ghosted',
      body: 'A worklist surfaces candidates who have waited too long without an answer, so the team closes the loop instead of hoping it is remembered.',
    },
    {
      icon: 'chat',
      tag: 'Decline reason',
      title: 'Candidates can say why they declined',
      body: 'When a candidate turns down an offer they can pick a reason, which feeds straight back into your reports.',
    },
  ];
}
