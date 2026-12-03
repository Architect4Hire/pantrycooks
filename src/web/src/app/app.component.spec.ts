import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';

import { AppComponent } from './app.component';
import { ConsentService } from './core/consent/consent.service';

describe('AppComponent', () => {
  let consent: { start: jasmine.Spy; needsAnswer: ReturnType<typeof signal<boolean>> };

  beforeEach(async () => {
    consent = { start: jasmine.createSpy('start'), needsAnswer: signal(false) };
    await TestBed.configureTestingModule({
      imports: [AppComponent],
      providers: [provideRouter([]), { provide: ConsentService, useValue: consent }],
    }).compileComponents();
  });

  it('draws nothing but the routed page while there is nothing to ask', async () => {
    const fixture = TestBed.createComponent(AppComponent);
    fixture.detectChanges();
    await fixture.whenStable();

    const host = fixture.nativeElement as HTMLElement;
    expect(host.querySelector('router-outlet')).not.toBeNull();
    expect(host.textContent?.trim()).toBe('');
  });

  it('starts consent once the page has rendered in the browser', async () => {
    const fixture = TestBed.createComponent(AppComponent);
    expect(consent.start).not.toHaveBeenCalled();

    fixture.detectChanges();
    await fixture.whenStable();

    expect(consent.start).toHaveBeenCalledTimes(1);
  });
});
