import { Component, computed, inject, signal } from '@angular/core';
import { ActivatedRoute, Router } from '@angular/router';
import { HintComponent } from '../../shared/components/hint/hint';
import { ScopeBannerComponent } from '../../shared/components/scope-banner/scope-banner';
import { NO_CLIENT_SCOPE, clientScopeParams, describeClientScope, isClientScopeActive, readClientScope } from '../../shared/utils/client-scope';
import { SubmittalListComponent } from './submittal-list';
import { ListFilters, filterParams, readFilters } from './submittal-list-view';

/**
 * The Submittals page (Chunk 58b), at `/submittals`: who has been sent to which client, who has not answered, and what to do about it. The quick filters live in the address
 * (`?mine=1&awaiting=1&noReply=1&week=1&status=Sent&q=`) so a card elsewhere can link to exactly the rows it counts, and so is the client narrowing a link from a client's Summary carries
 * (`?clientId=&clientName=`), shown in a banner that can be dropped. Anyone who can open the board can open the page; the server returns only the tickets they may see.
 */
@Component({
  selector: 'app-submittals-page',
  standalone: true,
  imports: [HintComponent, ScopeBannerComponent, SubmittalListComponent],
  template: `
    <div class="page submittals-page">
      <div class="page-header">
        <div class="page-header__title">
          <h1>
            Submittals
            <app-hint title="Why this matters" guide="ins-submittals">
              <strong>Question:</strong> who have I sent this week, and which clients haven't answered? <strong>Action:</strong> call the contact, or withdraw a stale submittal. A submittal with no answer after the company's feedback window (48 hours unless an admin changed it) is marked "No reply". No rates are shown here; Export CSV adds the presented bill and pay rates only if you have the View rates permission, and every export is recorded in the audit log.
            </app-hint>
          </h1>
          <p class="page-header__subtitle">Every candidate sent to a client, how long each has waited and what the client said.</p>
        </div>
      </div>

      @if (scopeActive()) {
        <app-scope-banner [label]="scopeLabel()" (cleared)="clearScope()" />
      }

      <app-submittal-list [clientId]="scope().clientId" [initialFilters]="initial" (filtersChange)="filtersChanged($event)" />
    </div>
  `,
})
export class SubmittalsPageComponent {
  private readonly route = inject(ActivatedRoute, { optional: true });
  private readonly router = inject(Router, { optional: true });

  private readonly get = (name: string) => this.route?.snapshot?.queryParamMap?.get(name) ?? null;

  readonly scope = signal(readClientScope(this.get));
  readonly scopeActive = computed(() => isClientScopeActive(this.scope()));
  readonly scopeLabel = computed(() => describeClientScope(this.scope()));
  readonly initial: ListFilters = readFilters(this.get);
  /** The filters as the list last reported them, so dropping the client keeps the rest. */
  private latest: ListFilters = this.initial;

  filtersChanged(filters: ListFilters): void {
    this.navigate(filters, this.scope());
  }

  clearScope(): void {
    this.scope.set(NO_CLIENT_SCOPE);
    this.navigate(this.latest, NO_CLIENT_SCOPE);
  }

  private navigate(filters: ListFilters, scope: ReturnType<typeof readClientScope>): void {
    this.latest = filters;
    void this.router?.navigate([], { relativeTo: this.route, queryParams: { ...clientScopeParams(scope), ...filterParams(filters) }, replaceUrl: true });
  }
}
