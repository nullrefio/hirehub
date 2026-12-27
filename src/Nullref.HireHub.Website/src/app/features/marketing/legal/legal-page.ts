import { Component, inject } from '@angular/core';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { LEGAL_DRAFT_BANNER, LEGAL_PAGES, LegalPage, LegalSlug } from './legal.config';

/**
 * '/terms', '/privacy', '/cookies' and '/dpa' -- one component, chosen by the
 * route's `data: { legal: <slug> }`. All text comes from legal.config.ts and is a DRAFT outline
 * for the owner or counsel to replace; the banner must stay until real text is in.
 */
@Component({
  selector: 'app-legal-page',
  standalone: true,
  imports: [RouterLink],
  templateUrl: './legal-page.html',
  styleUrl: './legal-page.scss',
})
export class LegalPageComponent {
  readonly banner = LEGAL_DRAFT_BANNER;
  readonly page: LegalPage = LEGAL_PAGES[inject(ActivatedRoute).snapshot.data['legal'] as LegalSlug] ?? LEGAL_PAGES.terms;
}
