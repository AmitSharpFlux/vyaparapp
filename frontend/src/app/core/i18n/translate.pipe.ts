import { inject, Pipe, PipeTransform } from '@angular/core';
import { TranslationService } from './translation.service';

/**
 * `{{ 'nav.orders' | t }}` or `{{ 'shell.pendingDrafts' | t: { count: 3 } }}`. Re-evaluates when the language
 * changes; the result is cached per key, parameters and language, so change detection stays cheap.
 */
@Pipe({ name: 't', pure: false })
export class TranslatePipe implements PipeTransform {
  private readonly translations = inject(TranslationService);
  private cacheKey = '';
  private cached = '';

  transform(key: string, params?: Record<string, string | number>): string {
    const cacheKey = `${this.translations.version()}|${key}|${params ? JSON.stringify(params) : ''}`;
    if (cacheKey !== this.cacheKey) {
      this.cacheKey = cacheKey;
      this.cached = this.translations.t(key, params);
    }
    return this.cached;
  }
}
