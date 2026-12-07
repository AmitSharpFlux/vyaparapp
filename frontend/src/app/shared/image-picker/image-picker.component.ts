import { Component, computed, input, OnDestroy, output, signal } from '@angular/core';

export const IMAGE_CONTENT_TYPES = ['image/png', 'image/jpeg', 'image/webp'];

/** Client-side check matching the API's image rules (the API re-checks the actual file content). */
export function imageFileError(file: File, maxBytes: number): string | null {
  if (!IMAGE_CONTENT_TYPES.includes(file.type)) return 'Choose a PNG, JPEG or WebP image.';
  if (file.size > maxBytes) return `The image must be ${Math.floor(maxBytes / 1024 / 1024)} MB or smaller.`;
  return null;
}

/**
 * Picks an image and previews it before upload. Emits the chosen file (or null when cleared); the parent decides
 * when to upload. Shows the current image when nothing new is chosen.
 */
@Component({
  selector: 'app-image-picker',
  template: `
    <div class="picker">
      <div class="ui-logo" [class.empty]="!shownUrl()">
        @if (shownUrl(); as url) { <img [src]="url" [alt]="label() + ' preview'" /> } @else { <span aria-hidden="true">🖼</span> }
      </div>
      <div class="controls">
        <label class="ui-btn ui-btn-secondary">
          {{ shownUrl() ? 'Choose another image' : 'Choose image' }}
          <input type="file" [accept]="accept" (change)="onSelected($event)" hidden [disabled]="disabled()" />
        </label>
        @if (previewUrl()) {
          <button class="ui-btn ui-btn-secondary" type="button" [disabled]="disabled()" (click)="clear()">Undo</button>
        } @else if (currentUrl() && removable()) {
          <button class="ui-btn ui-btn-danger" type="button" [disabled]="disabled()" (click)="removeRequested.emit()">Remove image</button>
        }
        @if (error(); as message) { <small class="ui-error" role="alert">{{ message }}</small> }
        @else { <small class="ui-muted">PNG, JPEG or WebP, up to {{ maxMb() }} MB.</small> }
      </div>
    </div>
  `,
  styles: `
    .picker { display: flex; flex-wrap: wrap; gap: 16px; align-items: center; }
    .controls { display: grid; gap: 8px; justify-items: start; }
    .ui-logo { width: 96px; height: 96px; }
    .ui-logo.empty { color: #9aa79f; }
  `,
})
export class ImagePickerComponent implements OnDestroy {
  readonly currentUrl = input<string | null>(null);
  readonly maxBytes = input(2 * 1024 * 1024);
  readonly label = input('Image');
  readonly disabled = input(false);
  /** Offer "Remove image" for the current image. */
  readonly removable = input(false);
  readonly fileChange = output<File | null>();
  readonly removeRequested = output<void>();

  protected readonly accept = IMAGE_CONTENT_TYPES.join(',');
  protected readonly previewUrl = signal<string | null>(null);
  protected readonly error = signal<string | null>(null);
  protected readonly shownUrl = computed(() => this.previewUrl() ?? this.currentUrl());
  protected readonly maxMb = computed(() => Math.floor(this.maxBytes() / 1024 / 1024));

  protected onSelected(event: Event): void {
    const element = event.target as HTMLInputElement;
    const file = element.files?.[0] ?? null;
    element.value = '';
    if (!file) return;
    const problem = imageFileError(file, this.maxBytes());
    this.error.set(problem);
    if (problem) return;
    this.setPreview(URL.createObjectURL(file));
    this.fileChange.emit(file);
  }

  /** Called by parents after a successful upload, or to discard the selection. */
  clear(): void {
    this.setPreview(null);
    this.error.set(null);
    this.fileChange.emit(null);
  }

  ngOnDestroy(): void {
    this.setPreview(null);
  }

  private setPreview(url: string | null): void {
    const previous = this.previewUrl();
    if (previous) URL.revokeObjectURL(previous);
    this.previewUrl.set(url);
  }
}
