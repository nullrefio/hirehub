import { Injectable, inject } from '@angular/core';
import { Title } from '@angular/platform-browser';
import { RouterStateSnapshot, TitleStrategy } from '@angular/router';

/** Tenant-branded, candidate-facing areas: their tab titles stay as the page sets them (no "HireHub:" prefix). */
const TENANT_BRANDED_PREFIXES = ['/careers', '/portal', '/scheduling', '/offers', '/set-password', '/act'];

/**
 * Staff-app tab titles read "HireHub: Board", "HireHub: Queues", ... Marketing titles written as
 * "Product | HireHub" become "HireHub: Product". A route without a title falls back to plain "HireHub"
 * rather than keeping the previous page's title.
 */
@Injectable({ providedIn: 'root' })
export class HireHubTitleStrategy extends TitleStrategy {
  private readonly title = inject(Title);

  override updateTitle(snapshot: RouterStateSnapshot): void {
    const routeTitle = this.buildTitle(snapshot);
    if (TENANT_BRANDED_PREFIXES.some((p) => snapshot.url === p || snapshot.url.startsWith(p + '/'))) {
      if (routeTitle !== undefined) this.title.setTitle(routeTitle);
      return;
    }
    this.title.setTitle(HireHubTitleStrategy.format(routeTitle));
  }

  static format(routeTitle: string | undefined): string {
    const t = routeTitle?.replace(/\s*\|\s*HireHub$/, '').trim();
    if (!t) return 'HireHub';
    if (t === 'HireHub' || t.startsWith('HireHub:') || t.startsWith('HireHub |')) return t;
    return `HireHub: ${t}`;
  }
}
