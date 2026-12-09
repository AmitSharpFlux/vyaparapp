import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable, tap } from 'rxjs';
import { environment } from '../../../environments/environment';
import { isLanguage, TranslationService } from './translation.service';

export interface UserPreferences {
  language: string;
  supportedLanguages: string[];
}

/** The signed-in person's language, kept on their profile so the server can translate their notifications. */
@Injectable({ providedIn: 'root' })
export class UserPreferencesService {
  private readonly http = inject(HttpClient);
  private readonly translations = inject(TranslationService);
  private readonly baseUrl = `${environment.apiBaseUrl}/auth/me/preferences`;

  /** Applies the profile's language after sign-in (the profile wins over this device's earlier choice). */
  load(): Observable<UserPreferences> {
    return this.http.get<UserPreferences>(this.baseUrl).pipe(
      tap((preferences) => {
        if (isLanguage(preferences?.language) && preferences.language !== this.translations.language()) {
          void this.translations.use(preferences.language);
        }
      }),
    );
  }

  save(language: string): Observable<UserPreferences> {
    return this.http.put<UserPreferences>(this.baseUrl, { language });
  }
}
