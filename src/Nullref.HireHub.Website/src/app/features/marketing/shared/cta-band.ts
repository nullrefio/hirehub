import { ChangeDetectionStrategy, Component, inject, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { AuthService } from '../../../core/auth/auth.service';

/** Closing call-to-action used at the bottom of every marketing page. */
@Component({
  selector: 'app-cta-band',
  standalone: true,
  imports: [RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styles: `
    .mk-band { position: relative; overflow: hidden; isolation: isolate; }
    .mk-band::before {
      content: ''; position: absolute; inset: 0; z-index: -1; opacity: 0.55;
      background: radial-gradient(rgba(255, 255, 255, 0.16) 1px, transparent 1px) 0 0 / 28px 28px;
      -webkit-mask: linear-gradient(90deg, transparent, #000 85%); mask: linear-gradient(90deg, transparent, #000 85%);
    }
    .cta__copy .mk-eyebrow { margin-bottom: 0.75rem; color: var(--mk-mint); }
  `,
  template: `
    <section class="mk-section mk-section--tight">
      <div class="mk-container">
        <div class="mk-band">
          <div class="cta__copy">
            <span class="mk-eyebrow mk-eyebrow--mint">Ready when you are</span>
            <h2>{{ heading() }}</h2>
            <p>{{ body() }}</p>
          </div>
          <div class="mk-band__actions">
            @if (auth.isAuthenticated()) {
              <a routerLink="/board" class="mk-btn mk-btn--on-dark mk-btn--lg">Open HireHub</a>
            } @else {
              <a routerLink="/create-tenant" class="mk-btn mk-btn--on-dark mk-btn--lg">Create your workspace</a>
              <a routerLink="/demo" class="mk-btn mk-btn--outline-on-dark mk-btn--lg">Explore the live demo</a>
            }
          </div>
        </div>
      </div>
    </section>
  `,
})
export class CtaBandComponent {
  readonly auth = inject(AuthService);
  readonly heading = input('Set up your hiring pipeline this afternoon.');
  readonly body = input(
    'Every feature is in the demo, and your first job can be live within the hour.',
  );
}
