import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { AuthenticationService } from '../../../core/auth/authentication.service';

/** Landing page of the password-reset link. The token comes from the link and works once, for 30 minutes. */
@Component({
  selector: 'app-reset-password',
  imports: [FormsModule, RouterLink],
  template: `<main class="card">
    <h1>Choose new password</h1>
    @if (!token) {
      <p role="alert">This reset link is incomplete. Ask for a new one.</p>
      <a routerLink="/auth/forgot-password">Request a new link</a>
    } @else {
      <form (ngSubmit)="submit()" #form="ngForm">
        <label>New password<input type="password" name="password" [(ngModel)]="password" minlength="10" required autocomplete="new-password"></label>
        <label>Repeat new password<input type="password" name="confirm" [(ngModel)]="confirm" required autocomplete="new-password"></label>
        @if (problem()) { <p role="alert">{{ problem() }}</p> }
        <button [disabled]="busy()">Update password</button>
      </form>
    }
  </main>`,
  styleUrl: 'auth-page.scss',
})
export class ResetPasswordComponent {
  private readonly auth = inject(AuthenticationService);
  private readonly router = inject(Router);
  readonly token = inject(ActivatedRoute).snapshot.queryParamMap.get('token');
  password = '';
  confirm = '';
  readonly busy = signal(false);
  readonly problem = signal<string | null>(null);

  submit(): void {
    if (this.password.length < 10) {
      this.problem.set('Use at least 10 characters.');
      return;
    }
    if (this.password !== this.confirm) {
      this.problem.set('The two passwords do not match.');
      return;
    }
    this.busy.set(true);
    this.problem.set(null);
    this.auth.resetPassword(this.token ?? '', this.password).subscribe({
      next: () => this.router.navigate(['/auth/login'], { queryParams: { reset: 1 } }),
      error: () => {
        this.busy.set(false);
        this.problem.set('This reset link is invalid or has expired. Ask for a new one.');
      },
    });
  }
}
