import { HttpErrorResponse } from '@angular/common/http';
import { inject, Injectable, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { OfflineStoreService } from '../../../core/offline/offline-store.service';
import { CreateOrderInput, Order } from '../order.models';
import { OrderService } from '../order.service';

export type OfflineDraftStatus = 'pending' | 'syncing' | 'synced' | 'failed';

/** An order prepared offline. Only drafts: confirming, invoicing and payments always need the server. */
export interface OfflineDraft {
  clientDraftId: string;
  input: CreateOrderInput & { expectedFulfillmentDate?: string | null; clientDraftId: string };
  customerLabel: string;
  lineLabels: string[];
  createdAt: string;
  status: OfflineDraftStatus;
  attempts: number;
  error: string | null;
  orderId: string | null;
  orderNumber: string | null;
  syncedAt: string | null;
}

const PREFIX = 'draft:';

/**
 * Draft orders saved on this device and sent to the server when online. Each draft carries a client id, and the
 * server returns the order already created for that id, so a draft is never created twice (lost responses, two tabs,
 * retries). Sync only ever creates new drafts: it never updates an order that exists on the server, so offline data
 * can never overwrite newer server data. A draft the server rejects (e.g. a SKU discontinued meanwhile) is kept with
 * the reason until the user discards it.
 */
@Injectable({ providedIn: 'root' })
export class OfflineDraftService {
  private readonly store = inject(OfflineStoreService);
  private readonly orders = inject(OrderService);
  private syncing: Promise<number> | null = null;

  readonly drafts = signal<OfflineDraft[]>([]);
  readonly pendingCount = signal(0);

  async load(): Promise<OfflineDraft[]> {
    const drafts = (await this.store.list<OfflineDraft>(PREFIX)).sort((a, b) => b.createdAt.localeCompare(a.createdAt));
    this.drafts.set(drafts);
    this.pendingCount.set(drafts.filter((d) => d.status === 'pending' || d.status === 'syncing').length);
    return drafts;
  }

  async save(input: CreateOrderInput & { expectedFulfillmentDate?: string | null }, customerLabel: string, lineLabels: string[]): Promise<OfflineDraft> {
    if (input.newCustomer) throw new Error('New customers cannot be created offline.');
    const clientDraftId = newId();
    const draft: OfflineDraft = {
      clientDraftId,
      input: { ...input, newCustomer: null, clientDraftId },
      customerLabel,
      lineLabels,
      createdAt: new Date().toISOString(),
      status: 'pending',
      attempts: 0,
      error: null,
      orderId: null,
      orderNumber: null,
      syncedAt: null,
    };
    await this.store.set(PREFIX + clientDraftId, draft);
    await this.load();
    return draft;
  }

  async discard(clientDraftId: string): Promise<void> {
    await this.store.delete(PREFIX + clientDraftId);
    await this.load();
  }

  /** Removes drafts that reached the server (they are now regular drafts there). */
  async clearSynced(): Promise<void> {
    for (const draft of await this.load()) if (draft.status === 'synced') await this.store.delete(PREFIX + draft.clientDraftId);
    await this.load();
  }

  /** Sends pending drafts. Concurrent calls share one run. Returns how many were synced. */
  sync(): Promise<number> {
    this.syncing ??= this.runSync().finally(() => (this.syncing = null));
    return this.syncing;
  }

  private async runSync(): Promise<number> {
    let synced = 0;
    for (const draft of await this.load()) {
      if (draft.status !== 'pending' && draft.status !== 'syncing') continue;
      await this.update({ ...draft, status: 'syncing' });
      try {
        const order: Order = await firstValueFrom(this.orders.create(draft.input));
        await this.update({ ...draft, status: 'synced', attempts: draft.attempts + 1, error: null, orderId: order.orderId, orderNumber: order.orderNumber, syncedAt: new Date().toISOString() });
        synced++;
      } catch (error) {
        if (isNetworkError(error)) {
          // Still offline (or the server is down): try again later, nothing lost.
          await this.update({ ...draft, status: 'pending', attempts: draft.attempts + 1 });
          break;
        }
        await this.update({ ...draft, status: 'failed', attempts: draft.attempts + 1, error: messageOf(error) });
      }
    }
    await this.load();
    return synced;
  }

  private async update(draft: OfflineDraft): Promise<void> {
    await this.store.set(PREFIX + draft.clientDraftId, draft);
  }
}

function isNetworkError(error: unknown): boolean {
  return error instanceof HttpErrorResponse ? error.status === 0 || error.status >= 500 : true;
}

function messageOf(error: unknown): string {
  if (error instanceof HttpErrorResponse) {
    const body = error.error as { detail?: string; title?: string; errors?: Record<string, string[]> } | null;
    const field = body?.errors ? Object.values(body.errors).flat()[0] : undefined;
    return field ?? body?.detail ?? body?.title ?? `Error ${error.status}`;
  }
  return 'The draft could not be sent.';
}

function newId(): string {
  if (typeof crypto !== 'undefined' && typeof crypto.randomUUID === 'function') return crypto.randomUUID();
  return 'xxxxxxxx-xxxx-4xxx-yxxx-xxxxxxxxxxxx'.replace(/[xy]/g, (c) => {
    const r = (Math.random() * 16) | 0;
    return (c === 'x' ? r : (r & 0x3) | 0x8).toString(16);
  });
}
