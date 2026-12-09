import { Component, inject, OnInit, signal } from '@angular/core';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { AuthenticationService } from '../../../core/auth/authentication.service';

/** Landing page of the e-mail verification link: confirms the token once and says how it went. */
@Component({
  selector: 'app-verify-email',
  imports: [RouterLink],
  template: `<main class="card">
    <h1>Confirm e-mail</h1>
    @switch (state()) {
      @case ('working') { <p role="status">Confirming your e-mail address…</p> }
      @case ('done') { <p role="status">Your e-mail address is confirmed. You can sign in now.</p> }
      @default { <p role="alert">This link is invalid or has expired. Sign in and ask for a new one.</p> }
    }
    <a routerLink="/auth/login">Go to sign in</a>
  </main>`,
  styleUrl: '../forgot-password/auth-page.scss',
})
export class VerifyEmailComponent implements OnInit {
  private readonly auth = inject(AuthenticationService);
  private readonly route = inject(ActivatedRoute);
  readonly state = signal<'working' | 'done' | 'failed'>('working');

  ngOnInit(): void {
    const token = this.route.snapshot.queryParamMap.get('token');
    if (!token) {
      this.state.set('failed');
      return;
    }
    this.auth.verifyEmail(token).subscribe({ next: () => this.state.set('done'), error: () => this.state.set('failed') });
  }
}
