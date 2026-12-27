import { Component } from '@angular/core';
import { RouterLink } from '@angular/router';
import { CtaBandComponent } from '../shared/cta-band';
import { MkIconComponent } from '../shared/mk-icon';
import { mailto } from '../site.config';

/**
 * '/about' -- who is behind HireHub. Contains no invented facts (no founding year, team size,
 * customer counts or addresses). OWNER TO REVIEW: add a founder note and any real company
 * details you want public.
 */
@Component({
  selector: 'app-about',
  standalone: true,
  imports: [RouterLink, CtaBandComponent, MkIconComponent],
  templateUrl: './about.html',
  styleUrl: './about.scss',
})
export class AboutComponent {
  readonly contactLink = mailto('Hello from the HireHub site');
  readonly beliefs = [
    { icon: 'heart', title: 'Candidates are people', body: 'Every applicant deserves to know where they stand and to get a real answer.' },
    { icon: 'users', title: 'Small teams deserve real tools', body: 'The structure larger companies buy should not need an enterprise budget or an implementation project.' },
    { icon: 'scale', title: 'People decide', body: 'Structured evidence in front of your team, and no algorithm choosing who gets hired.' },
  ];
}
