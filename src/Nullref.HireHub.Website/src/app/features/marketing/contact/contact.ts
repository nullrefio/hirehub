import { Component } from '@angular/core';
import { RouterLink } from '@angular/router';
import { CtaBandComponent } from '../shared/cta-band';
import { MkIconComponent } from '../shared/mk-icon';
import { CONTACT_EMAIL, mailto } from '../site.config';

interface ContactReason {
  icon: string;
  title: string;
  body: string;
  cta: string;
  href: string;
}

/**
 * '/contact' -- mailto links only. There is deliberately NO form and NO backend endpoint.
 * The address is the placeholder in site.config.ts (owner to replace).
 */
@Component({
  selector: 'app-contact',
  standalone: true,
  imports: [RouterLink, CtaBandComponent, MkIconComponent],
  templateUrl: './contact.html',
  styleUrl: './contact.scss',
})
export class ContactComponent {
  readonly email = CONTACT_EMAIL;

  readonly reasons: ContactReason[] = [
    {
      icon: 'calendar',
      title: 'Book a demo',
      body: 'Want a walkthrough with a person? Tell us about your team and we will set up a time.',
      cta: 'Email us to book a demo',
      href: mailto('Book a HireHub demo', 'Company:\nTeam size:\nHires per year:\n'),
    },
    {
      icon: 'chat',
      title: 'Talk to us',
      body: 'Questions about features or whether HireHub is the right fit.',
      cta: 'Send a question',
      href: mailto('A question about HireHub'),
    },
    {
      icon: 'inbox',
      title: 'Help moving over',
      body: 'Coming from spreadsheets or another tool? We can help you plan the move.',
      cta: 'Ask about migration',
      href: mailto('Help switching to HireHub'),
    },
  ];
}
