import { provideHttpClient, withFetch, withInterceptors } from '@angular/common/http';
import { ApplicationConfig, provideBrowserGlobalErrorListeners } from '@angular/core';
import { provideClientHydration } from '@angular/platform-browser';
import { provideRouter } from '@angular/router';

import { routes } from './app.routes';
import { gatewayInterceptor } from './core/gateway.interceptor';

/**
 * Both halves' providers. HTTP goes to the gateway, which serves the page, so every call is a root-relative path on
 * the page's own origin; `gatewayInterceptor` puts the antiforgery token on the unsafe ones (RP.0.5).
 */
export const appConfig: ApplicationConfig = {
  providers: [
    provideBrowserGlobalErrorListeners(),
    provideRouter(routes),
    provideClientHydration(),
    provideHttpClient(withFetch(), withInterceptors([gatewayInterceptor])),
  ],
};
