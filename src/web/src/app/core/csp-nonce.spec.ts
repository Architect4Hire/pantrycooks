import { CSP_NONCE, REQUEST_CONTEXT } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { BEFORE_APP_SERIALIZED } from '@angular/platform-server';

import { provideServerCspNonce } from './csp-nonce';

describe('provideServerCspNonce', () => {
  const nonce = 'AbCdEfGhIjKlMnOpQrStUw==';

  it('takes the nonce from the request context server.ts passes', () => {
    TestBed.configureTestingModule({
      providers: [provideServerCspNonce(), { provide: REQUEST_CONTEXT, useValue: { cspNonce: nonce } }],
    });
    expect(TestBed.inject(CSP_NONCE)).toBe(nonce);
  });

  it('is no nonce outside a request', () => {
    TestBed.configureTestingModule({ providers: [provideServerCspNonce()] });
    expect(TestBed.inject(CSP_NONCE)).toBeNull();
  });

  it('gives the build-time event-dispatch script the nonce before the page is serialized', () => {
    const script = document.createElement('script');
    script.id = 'ng-event-dispatch-contract';
    document.body.appendChild(script);
    TestBed.configureTestingModule({
      providers: [provideServerCspNonce(), { provide: REQUEST_CONTEXT, useValue: { cspNonce: nonce } }],
    });

    for (const callback of TestBed.inject(BEFORE_APP_SERIALIZED)) callback();

    expect(script.getAttribute('nonce')).toBe(nonce);
    script.remove();
  });
});
