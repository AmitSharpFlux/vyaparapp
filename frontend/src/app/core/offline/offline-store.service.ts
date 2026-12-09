import { computed, inject, Injectable } from '@angular/core';
import { AuthenticationService } from '../auth/authentication.service';

interface StoredRecord<T = unknown> {
  key: string;
  scope: string;
  value: T;
  updatedAt: string;
}

const DB_NAME = 'vyapar-offline';
const STORE = 'records';
const VERSION = 1;

/**
 * Small key-value store for offline use, in IndexedDB (memory when IndexedDB is unavailable, e.g. in tests or
 * private windows). Every key is scoped to the signed-in user, business and shop, so one person never sees another's
 * data on a shared device, and switching shop never mixes data. Only business data needed to work offline is kept
 * (catalogue, customers, draft orders); tokens and passwords are never stored here.
 */
@Injectable({ providedIn: 'root' })
export class OfflineStoreService {
  private readonly auth = inject(AuthenticationService);
  private readonly memory = new Map<string, StoredRecord>();
  private database: Promise<IDBDatabase | null> | null = null;

  /** `user:tenant:shop`, or null when signed out / no shop selected. */
  readonly scope = computed(() => {
    const user = this.auth.activeUserId();
    const tenant = this.auth.activeTenantId();
    const shop = this.auth.activeShopId();
    return user && tenant && shop ? `${user}:${tenant}:${shop}` : null;
  });

  async get<T>(key: string): Promise<T | null> {
    const scope = this.scope();
    if (!scope) return null;
    const record = await this.read<T>(`${scope}|${key}`);
    return record ? record.value : null;
  }

  async getWithTime<T>(key: string): Promise<{ value: T; updatedAt: string } | null> {
    const scope = this.scope();
    if (!scope) return null;
    const record = await this.read<T>(`${scope}|${key}`);
    return record ? { value: record.value, updatedAt: record.updatedAt } : null;
  }

  async set<T>(key: string, value: T): Promise<void> {
    const scope = this.scope();
    if (!scope) return;
    await this.write({ key: `${scope}|${key}`, scope, value, updatedAt: new Date().toISOString() });
  }

  async delete(key: string): Promise<void> {
    const scope = this.scope();
    if (!scope) return;
    await this.remove([`${scope}|${key}`]);
  }

  /** Values of the current scope whose key starts with the prefix. */
  async list<T>(prefix: string): Promise<T[]> {
    const scope = this.scope();
    if (!scope) return [];
    const records = await this.all();
    return records.filter((r) => r.scope === scope && r.key.startsWith(`${scope}|${prefix}`)).map((r) => r.value as T);
  }

  /** Removes the current scope's records whose key starts with the prefix (everything when empty). */
  async clearScope(prefix = ''): Promise<void> {
    const scope = this.scope();
    if (!scope) return;
    const records = await this.all();
    await this.remove(records.filter((r) => r.scope === scope && r.key.startsWith(`${scope}|${prefix}`)).map((r) => r.key));
  }

  /** Removes everything this user stored on this device, for all businesses and shops (used on sign-out). */
  async clearUser(): Promise<void> {
    const user = this.auth.activeUserId();
    if (!user) return;
    const records = await this.all();
    await this.remove(records.filter((r) => r.scope.startsWith(`${user}:`)).map((r) => r.key));
  }

  // ------------------------------------------------------------------ storage

  private open(): Promise<IDBDatabase | null> {
    this.database ??= new Promise((resolve) => {
      if (typeof indexedDB === 'undefined') {
        resolve(null);
        return;
      }
      try {
        const request = indexedDB.open(DB_NAME, VERSION);
        request.onupgradeneeded = () => {
          const db = request.result;
          if (!db.objectStoreNames.contains(STORE)) db.createObjectStore(STORE, { keyPath: 'key' }).createIndex('scope', 'scope');
        };
        request.onsuccess = () => resolve(request.result);
        request.onerror = () => resolve(null);
        request.onblocked = () => resolve(null);
      } catch {
        resolve(null);
      }
    });
    return this.database;
  }

  private async read<T>(key: string): Promise<StoredRecord<T> | null> {
    const db = await this.open();
    if (!db) return (this.memory.get(key) as StoredRecord<T> | undefined) ?? null;
    return new Promise((resolve) => {
      const request = db.transaction(STORE, 'readonly').objectStore(STORE).get(key);
      request.onsuccess = () => resolve((request.result as StoredRecord<T> | undefined) ?? null);
      request.onerror = () => resolve(null);
    });
  }

  private async all(): Promise<StoredRecord[]> {
    const db = await this.open();
    if (!db) return [...this.memory.values()];
    return new Promise((resolve) => {
      const request = db.transaction(STORE, 'readonly').objectStore(STORE).getAll();
      request.onsuccess = () => resolve((request.result as StoredRecord[]) ?? []);
      request.onerror = () => resolve([]);
    });
  }

  private async write(record: StoredRecord): Promise<void> {
    const db = await this.open();
    if (!db) {
      this.memory.set(record.key, structuredCloneSafe(record));
      return;
    }
    await new Promise<void>((resolve, reject) => {
      const tx = db.transaction(STORE, 'readwrite');
      tx.objectStore(STORE).put(record);
      tx.oncomplete = () => resolve();
      tx.onerror = () => reject(tx.error);
      tx.onabort = () => reject(tx.error);
    });
  }

  private async remove(keys: string[]): Promise<void> {
    if (!keys.length) return;
    const db = await this.open();
    if (!db) {
      keys.forEach((k) => this.memory.delete(k));
      return;
    }
    await new Promise<void>((resolve) => {
      const tx = db.transaction(STORE, 'readwrite');
      const store = tx.objectStore(STORE);
      keys.forEach((k) => store.delete(k));
      tx.oncomplete = () => resolve();
      tx.onerror = () => resolve();
    });
  }
}

function structuredCloneSafe<T>(value: T): T {
  return typeof structuredClone === 'function' ? structuredClone(value) : (JSON.parse(JSON.stringify(value)) as T);
}
