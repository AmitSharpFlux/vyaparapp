import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { AuthenticationService } from '../../../core/auth/authentication.service';
import { TranslatePipe } from '../../../core/i18n/translate.pipe';
import { TranslationService } from '../../../core/i18n/translation.service';

@Component({
  selector: 'app-login',
  imports: [FormsModule, RouterLink, TranslatePipe],
  template: `
    <main class="card">
      <h1>{{ 'auth.welcome' | t }}</h1>
      <form (ngSubmit)="submit()">
        <label>{{ 'auth.email' | t }}<input type="email" name="email" autocomplete="username" [(ngModel)]="email" required></label>
        <label>{{ 'auth.password' | t }}<input type="password" name="password" autocomplete="current-password" [(ngModel)]="password" required></label>
        <button [disabled]="busy()">{{ 'auth.signIn' | t }}</button>
        @if (error()) { <p class="error" role="alert">{{ 'auth.invalid' | t }}</p> }
      </form>
      <p><a routerLink="/auth/forgot-password">{{ 'auth.forgot' | t }}</a> &middot; <a routerLink="/auth/register">{{ 'auth.createAccount' | t }}</a></p>
      <p class="languages" role="group" [attr.aria-label]="'auth.language' | t">
        @for (option of translations.languages; track option.code) {
          <button type="button" class="language" [class.selected]="translations.language() === option.code" [attr.lang]="option.code"
            [attr.aria-pressed]="translations.language() === option.code" (click)="translations.use(option.code)">{{ option.nativeName }}</button>
        }
      </p>
    </main>
  `,
  styleUrl: 'auth-page.scss',
  styles: [`
    .languages { display: flex; flex-wrap: wrap; justify-content: center; gap: 8px; margin-top: 18px; }
    .language { min-height: 36px; padding: 4px 12px; border: 1px solid #d5e0d7; border-radius: 18px; color: #285b43; background: #fff; cursor: pointer; }
    .language.selected { border-color: #285b43; color: #fff; background: #285b43; }
  `],
})
export class LoginComponent {
  private auth = inject(AuthenticationService);
  private router = inject(Router);
  protected readonly translations = inject(TranslationService);
  email = '';
  password = '';
  error = signal(false);
  busy = signal(false);

  submit() {
    this.busy.set(true);
    this.error.set(false);
    this.auth.login(this.email, this.password).subscribe({
      next: (r) => {
        this.busy.set(false);
        this.router.navigate([r.tenants.length === 0 ? '/onboarding/shop' : r.tenants.length > 1 ? '/auth/select-tenant' : r.activeTenantId ? '/' : '/auth/select-tenant']);
      },
      error: () => {
        this.busy.set(false);
        this.error.set(true);
      },
    });
  }
}
