import { computed, Injectable, signal } from '@angular/core';
import english from './translations/en.json';

/** A translation file: nested objects of strings. Keys are read with dots, e.g. `nav.orders`. */
export interface TranslationDictionary {
  [key: string]: string | TranslationDictionary;
}

export type LanguageCode = 'en' | 'hi' | 'mr';

export interface LanguageOption {
  code: LanguageCode;
  /** The language's own name, shown in the language picker. */
  nativeName: string;
  englishName: string;
}

/**
 * Supported UI languages. To add one: add a translation file next to `en.json` with the same keys, add it here and
 * to `loaders`, and add it to the server's `UserLanguages` (which also translates notifications).
 */
export const LANGUAGES: readonly LanguageOption[] = [
  { code: 'en', nativeName: 'English', englishName: 'English' },
  { code: 'hi', nativeName: 'हिन्दी', englishName: 'Hindi' },
  { code: 'mr', nativeName: 'मराठी', englishName: 'Marathi' },
];

const loaders: Record<LanguageCode, () => Promise<TranslationDictionary>> = {
  en: () => Promise.resolve(english as TranslationDictionary),
  // Loaded on demand as separate chunks (cached by the service worker for offline use).
  hi: () => import('./translations/hi.json').then((m) => m.default as TranslationDictionary),
  mr: () => import('./translations/mr.json').then((m) => m.default as TranslationDictionary),
};

const STORAGE_KEY = 'vyapar_language';

export function isLanguage(value: unknown): value is LanguageCode {
  return typeof value === 'string' && LANGUAGES.some((l) => l.code === value);
}

let active: TranslationService | null = null;

/**
 * Translates outside components (validation helpers, services). Uses the application's translation service once it
 * exists; English otherwise.
 */
export function translate(key: string, params?: Record<string, string | number>): string {
  return active ? active.t(key, params) : lookup(english as TranslationDictionary, key, params) ?? key;
}

function lookup(dictionary: TranslationDictionary | undefined, key: string, params?: Record<string, string | number>): string | null {
  let node: string | TranslationDictionary | undefined = dictionary;
  for (const part of key.split('.')) {
    if (!node || typeof node === 'string') return null;
    node = node[part];
  }
  if (typeof node !== 'string') return null;
  return params ? node.replace(/\{(\w+)\}/g, (match, name: string) => (name in params ? String(params[name]) : match)) : node;
}

/**
 * The UI language. The choice is kept on this device (local storage holds only the language code, nothing
 * sensitive) and, when signed in, on the user's profile so notifications use it too. Missing translations fall back to
 * English, then to the key. Master data (product, customer, shop names) is never translated: it is shown as entered.
 */
@Injectable({ providedIn: 'root' })
export class TranslationService {
  private readonly dictionaries = signal<Partial<Record<LanguageCode, TranslationDictionary>>>({ en: english as TranslationDictionary });
  private readonly current = signal<LanguageCode>('en');

  readonly language = this.current.asReadonly();
  readonly languages = LANGUAGES;
  /** Changes whenever the language or a dictionary changes; the `t` pipe uses it to re-render. */
  readonly version = computed(() => `${this.current()}:${Object.keys(this.dictionaries()).length}`);

  constructor() {
    active = this;
  }

  /** Applies the language saved on this device (or the browser's language when supported). */
  async init(): Promise<void> {
    const saved = this.storedLanguage();
    const browser = typeof navigator !== 'undefined' ? navigator.language?.slice(0, 2) : null;
    const initial = saved ?? (isLanguage(browser) ? browser : 'en');
    await this.use(initial, false);
  }

  /** Switches the language; loads its file first. Unknown codes are ignored. */
  async use(language: string, remember = true): Promise<void> {
    if (!isLanguage(language)) return;
    if (!this.dictionaries()[language]) {
      try {
        const dictionary = await loaders[language]();
        this.dictionaries.update((all) => ({ ...all, [language]: dictionary }));
      } catch {
        return; // Offline and not cached yet: stay on the current language.
      }
    }
    this.current.set(language);
    if (remember) this.store(language);
    if (typeof document !== 'undefined') document.documentElement.lang = language;
  }

  t(key: string, params?: Record<string, string | number>): string {
    const all = this.dictionaries();
    return lookup(all[this.current()], key, params) ?? lookup(all.en, key, params) ?? key;
  }

  /** Whether the current language has its own text for the key (not the English fallback). */
  has(key: string): boolean {
    return lookup(this.dictionaries()[this.current()], key) !== null;
  }

  private storedLanguage(): LanguageCode | null {
    try {
      const value = localStorage.getItem(STORAGE_KEY);
      return isLanguage(value) ? value : null;
    } catch {
      return null;
    }
  }

  private store(language: LanguageCode): void {
    try {
      localStorage.setItem(STORAGE_KEY, language);
    } catch {
      // Storage unavailable (private mode): the choice lasts for this session only.
    }
  }
}
