import { Injectable, signal } from '@angular/core';

export interface Toast {
  id: number;
  text: string;
  detail?: string;
  link?: string | null;
  tone: 'info' | 'success' | 'warning';
}

/** Short messages shown at the bottom of the screen for a few seconds (status changes, synced drafts, incoming push). */
@Injectable({ providedIn: 'root' })
export class ToastService {
  private next = 1;
  readonly toasts = signal<Toast[]>([]);

  show(text: string, options: { detail?: string; link?: string | null; tone?: Toast['tone']; durationMs?: number } = {}): number {
    const id = this.next++;
    this.toasts.update((list) => [...list.slice(-2), { id, text, detail: options.detail, link: options.link ?? null, tone: options.tone ?? 'info' }]);
    const duration = options.durationMs ?? 5000;
    if (duration > 0) setTimeout(() => this.dismiss(id), duration);
    return id;
  }

  dismiss(id: number): void {
    this.toasts.update((list) => list.filter((t) => t.id !== id));
  }
}
