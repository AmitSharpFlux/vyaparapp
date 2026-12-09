import { Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { TranslatePipe } from '../../core/i18n/translate.pipe';
import { translate } from '../../core/i18n/translation.service';
import { applyServerErrors, errorMessage } from '../../shared/validation/form-validators';
import { NotificationsService } from './notifications.service';

/** A message from the shop's managers to everyone in the shop (shop_settings.manage; enforced by the server too). */
@Component({
  selector: 'app-announcement-form',
  imports: [ReactiveFormsModule, RouterLink, TranslatePipe],
  template: `
    <header class="ui-page-heading">
      <div>
        <p class="ui-eyebrow">{{ 'nav.business' | t }}</p>
        <h1>{{ 'announcement.title' | t }}</h1>
        <p>{{ 'announcement.subtitle' | t }}</p>
      </div>
      <a class="ui-btn ui-btn-secondary" routerLink="/notifications">{{ 'notifications.backToList' | t }}</a>
    </header>

    @if (notice(); as message) { <p class="ui-alert ui-alert-success" role="status">{{ message }}</p> }
    @if (error(); as message) { <p class="ui-alert" role="alert">{{ message }}</p> }

    <form class="ui-card ui-form" [formGroup]="form" (ngSubmit)="send()" novalidate>
      <label class="ui-field">
        <span>{{ 'announcement.heading' | t }}</span>
        <input formControlName="title" maxlength="120" autocomplete="off" />
        @if (fieldError('title', 'announcement.heading'); as message) { <small class="ui-error">{{ message }}</small> }
      </label>
      <label class="ui-field">
        <span>{{ 'announcement.message' | t }}</span>
        <textarea formControlName="message" rows="4" maxlength="800"></textarea>
        @if (fieldError('message', 'announcement.message'); as message) { <small class="ui-error">{{ message }}</small> }
      </label>
      <label class="ui-field">
        <span>{{ 'announcement.link' | t }}</span>
        <input formControlName="link" placeholder="/products" autocomplete="off" />
        <small class="ui-muted">{{ 'announcement.linkHelp' | t }}</small>
        @if (fieldError('link', 'announcement.link'); as message) { <small class="ui-error">{{ message }}</small> }
      </label>
      <div class="ui-actions">
        <button class="ui-btn" type="submit" [disabled]="busy()">{{ busy() ? ('common.loading' | t) : ('announcement.send' | t) }}</button>
      </div>
    </form>
  `,
})
export class AnnouncementFormComponent {
  private readonly fb = inject(FormBuilder);
  private readonly service = inject(NotificationsService);
  protected readonly busy = signal(false);
  protected readonly notice = signal<string | null>(null);
  protected readonly error = signal<string | null>(null);

  protected readonly form = this.fb.nonNullable.group({
    title: ['', [Validators.required, Validators.minLength(3), Validators.maxLength(120)]],
    message: ['', [Validators.required, Validators.minLength(3), Validators.maxLength(800)]],
    link: ['', [Validators.maxLength(300), Validators.pattern(/^\/(?!\/)[A-Za-z0-9/_?=&.-]*$/)]],
  });

  protected fieldError(name: 'title' | 'message' | 'link', labelKey: string): string | null {
    return errorMessage(this.form.controls[name], translate(labelKey));
  }

  protected send(): void {
    this.notice.set(null);
    this.error.set(null);
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }
    const value = this.form.getRawValue();
    this.busy.set(true);
    this.service.announce({ title: value.title.trim(), message: value.message.trim(), link: value.link.trim() || null }).subscribe({
      next: () => {
        this.busy.set(false);
        this.form.reset();
        this.notice.set(translate('announcement.sent'));
      },
      error: (error: unknown) => {
        this.busy.set(false);
        this.error.set(applyServerErrors(this.form, error) || translate('announcement.failed'));
      },
    });
  }
}
