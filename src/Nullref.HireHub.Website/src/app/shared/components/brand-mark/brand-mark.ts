import { Component, Input } from '@angular/core';

/**
 * HireHub logo mark ("Pipeline H"): two stage columns joined by a candidate card moving forward.
 * Colors are fixed brand colors, not theme tokens, so the mark never changes with tenant branding
 * or light/dark mode. Decorative: put the accessible name on the surrounding link.
 * Master artwork lives in public/brand/hirehub-mark.svg; keep the two in sync.
 */
@Component({
  selector: 'app-brand-mark',
  standalone: true,
  host: {
    'aria-hidden': 'true',
    '[style.width.px]': 'size',
    '[style.height.px]': 'size',
    style: 'display: inline-flex; flex-shrink: 0; line-height: 0;',
  },
  template: `
    <svg xmlns="http://www.w3.org/2000/svg" width="100%" height="100%" viewBox="0 0 64 64" focusable="false">
      <rect width="64" height="64" rx="16" fill="#6252F0" />
      <rect x="14" y="14" width="9" height="36" rx="4.5" fill="#FFFFFF" />
      <rect x="38" y="14" width="9" height="36" rx="4.5" fill="#FFFFFF" />
      <rect x="19" y="26.5" width="34" height="11" rx="4" fill="#3EE0A1" stroke="#6252F0" stroke-width="3" />
    </svg>
  `,
})
export class BrandMarkComponent {
  @Input() size = 30;
}
