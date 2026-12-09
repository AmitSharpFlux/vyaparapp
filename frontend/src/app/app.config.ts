import { ApplicationConfig, inject, isDevMode, provideAppInitializer, provideBrowserGlobalErrorListeners } from '@angular/core';
import { provideRouter, Router, withComponentInputBinding, withNavigationErrorHandler } from '@angular/router';
import { provideHttpClient, withFetch, withInterceptors } from '@angular/common/http';
import { routes } from './app.routes';
import { provideServiceWorker } from '@angular/service-worker';
import { authenticationInterceptor } from './core/interceptors/authentication.interceptor';
import { connectivityInterceptor } from './core/pwa/connectivity.interceptor';
import { TranslationService } from './core/i18n/translation.service';

export const appConfig: ApplicationConfig = {
  providers: [
    provideBrowserGlobalErrorListeners(),
    provideHttpClient(withFetch(), withInterceptors([connectivityInterceptor, authenticationInterceptor])),
    provideRouter(
      routes,
      withComponentInputBinding(),
      // A page whose code is not on this device yet cannot open offline: show the offline page instead of a blank screen.
      withNavigationErrorHandler((error) => {
        const router = inject(Router);
        const chunkFailed = /dynamically imported module|Loading chunk|Failed to fetch/i.test(String(error.error?.message ?? error.error));
        if (chunkFailed && error.url !== '/offline') void router.navigate(['/offline'], { queryParams: { from: error.url } });
      }),
    ),
    provideAppInitializer(() => inject(TranslationService).init()),
    provideServiceWorker('ngsw-worker.js', {
      enabled: !isDevMode(),
      registrationStrategy: 'registerWhenStable:30000',
    }),
  ],
};
