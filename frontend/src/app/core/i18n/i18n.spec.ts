import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { Component, inject } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { FormControl, Validators } from '@angular/forms';
import { provideRouter } from '@angular/router';
import { environment } from '../../../environments/environment';
import { LoginComponent } from '../../features/auth/login/login.component';
import { errorMessage } from '../../shared/validation/form-validators';
import { AuthenticationService } from '../auth/authentication.service';
import { TranslatePipe } from './translate.pipe';
import { TranslationDictionary, translate, TranslationService } from './translation.service';
import en from './translations/en.json';
import hi from './translations/hi.json';
import mr from './translations/mr.json';
import { UserPreferencesService } from './user-preferences.service';

function keys(dictionary: TranslationDictionary, prefix = ''): string[] {
  return Object.entries(dictionary).flatMap(([key, value]) =>
    typeof value === 'string' ? [prefix + key] : keys(value, `${prefix}${key}.`));
}

function placeholders(dictionary: TranslationDictionary, key: string): string[] {
  const value = key.split('.').reduce<unknown>((node, part) => (node as TranslationDictionary)?.[part], dictionary);
  return (String(value).match(/\{\w+\}/g) ?? []).sort();
}

@Component({
  imports: [TranslatePipe],
  template: `<h1>{{ 'nav.orders' | t }}</h1><p>{{ 'shell.pendingDrafts' | t: { count: 2 } }}</p>`,
})
class HostComponent {
  readonly translations = inject(TranslationService);
}

describe('Translations', () => {
  beforeEach(() => {
    localStorage.clear();
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])] });
  });

  afterEach(async () => {
    await TestBed.inject(TranslationService).use('en');
    localStorage.clear();
  });

  it('has the same keys and placeholders in every language', () => {
    const english = keys(en as TranslationDictionary).sort();
    for (const dictionary of [hi, mr] as TranslationDictionary[]) {
      expect(keys(dictionary).sort()).toEqual(english);
      for (const key of english) expect(placeholders(dictionary, key)).toEqual(placeholders(en as TranslationDictionary, key));
    }
  });

  it('switches language at runtime, remembers it and falls back to English', async () => {
    const fixture = TestBed.createComponent(HostComponent);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    expect(element.querySelector('h1')!.textContent).toBe('Orders');
    expect(element.querySelector('p')!.textContent).toBe('2 draft(s) waiting to sync');

    await fixture.componentInstance.translations.use('mr');
    fixture.detectChanges();
    expect(element.querySelector('h1')!.textContent).toBe('ऑर्डर');
    expect(element.querySelector('p')!.textContent).toBe('2 मसुदे सिंक होण्याच्या प्रतीक्षेत');
    expect(localStorage.getItem('vyapar_language')).toBe('mr');
    expect(document.documentElement.lang).toBe('mr');

    // Unknown languages are ignored; unknown keys show the key.
    await fixture.componentInstance.translations.use('fr');
    expect(fixture.componentInstance.translations.language()).toBe('mr');
    expect(translate('no.such.key')).toBe('no.such.key');
  });

  it('restores the saved language on start', async () => {
    localStorage.setItem('vyapar_language', 'hi');
    const service = TestBed.inject(TranslationService);
    await service.init();
    expect(service.language()).toBe('hi');
    expect(service.t('nav.settings')).toBe('सेटिंग्स');
  });

  it('translates validation messages', async () => {
    const control = new FormControl('', Validators.required);
    control.markAsTouched();
    expect(errorMessage(control, 'Title')).toBe('Title is required.');
    await TestBed.inject(TranslationService).use('hi');
    expect(errorMessage(control, 'शीर्षक')).toBe('शीर्षक आवश्यक है।');
  });

  it('applies the language saved on the profile and saves changes', async () => {
    const http = TestBed.inject(HttpTestingController);
    const preferences = TestBed.inject(UserPreferencesService);
    preferences.load().subscribe();
    http.expectOne(`${environment.apiBaseUrl}/auth/me/preferences`).flush({ language: 'hi', supportedLanguages: ['en', 'hi', 'mr'] });
    await new Promise((resolve) => setTimeout(resolve));
    expect(TestBed.inject(TranslationService).language()).toBe('hi');

    preferences.save('mr').subscribe();
    const put = http.expectOne(`${environment.apiBaseUrl}/auth/me/preferences`);
    expect(put.request.method).toBe('PUT');
    expect(put.request.body).toEqual({ language: 'mr' });
    put.flush({ language: 'mr', supportedLanguages: ['en', 'hi', 'mr'] });
    http.verify();
  });

  it('lets people pick a language on the sign-in page', async () => {
    TestBed.overrideProvider(AuthenticationService, { useValue: { login: () => undefined } });
    const fixture = TestBed.createComponent(LoginComponent);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    expect(element.querySelector('h1')!.textContent).toBe('Welcome to Vyapar');
    const marathi = Array.from(element.querySelectorAll('button.language')).find((b) => b.textContent === 'मराठी') as HTMLButtonElement;
    marathi.click();
    await new Promise((resolve) => setTimeout(resolve));
    fixture.detectChanges();
    expect(element.querySelector('h1')!.textContent).toBe('व्यापारमध्ये स्वागत आहे');
    expect(marathi.getAttribute('aria-pressed')).toBe('true');
  });
});
