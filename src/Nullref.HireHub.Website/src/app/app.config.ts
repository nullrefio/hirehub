import { ApplicationConfig, inject, provideAppInitializer, provideBrowserGlobalErrorListeners } from '@angular/core';
import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { provideRouter, TitleStrategy, withInMemoryScrolling } from '@angular/router';
import { HireHubTitleStrategy } from './core/routing/hirehub-title-strategy';
import { routes } from './app.routes';
import { authInterceptor } from './core/http/auth.interceptor';
import { candidateAuthInterceptor } from './core/http/candidate-auth.interceptor';
import { AuthService } from './core/auth/auth.service';
import { ApiConfiguration } from './api/api-configuration';
import { environment } from '../environments/environment';

export const appConfig: ApplicationConfig = {
  providers: [
    provideBrowserGlobalErrorListeners(),
    // Marketing pages are long and link to #fragments (product page section nav), so scroll to
    // the top on navigation and honour anchors.
    provideRouter(
      routes,
      withInMemoryScrolling({ scrollPositionRestoration: 'top', anchorScrolling: 'enabled' }),
    ),
    { provide: TitleStrategy, useClass: HireHubTitleStrategy },
    provideHttpClient(withInterceptors([authInterceptor, candidateAuthInterceptor])),
    // Correct a stale cached user (localStorage) after role changes: fire-and-forget GET /users/me
    // when a token exists. Deliberately not awaited, so a slow API never delays first paint.
    provideAppInitializer(() => {
      inject(AuthService).refreshSession().subscribe();
    }),
    {
      provide: ApiConfiguration,
      useFactory: () => {
        const config = new ApiConfiguration();
        config.rootUrl = environment.apiBaseUrl.replace(/\/api\/v1\/?$/, '');
        return config;
      },
    },
  ],
};
