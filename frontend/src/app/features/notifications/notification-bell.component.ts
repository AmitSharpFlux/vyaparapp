import { Component, DestroyRef, inject, OnInit } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { NavigationEnd, Router, RouterLink } from '@angular/router';
import { filter, interval, startWith, switchMap, catchError, EMPTY, merge } from 'rxjs';
import { NotificationsService } from './notifications.service';
import { ConnectivityService } from '../../core/pwa/connectivity.service';
import { TranslatePipe } from '../../core/i18n/translate.pipe';

/** Header bell with the unread count. Polls once a minute and after each navigation while online; failures are silent. */
@Component({
  selector: 'app-notification-bell',
  imports: [RouterLink, TranslatePipe],
  template: `
    <a class="bell" routerLink="/notifications"
       [attr.aria-label]="service.unread() ? ('notifications.bellUnread' | t: { count: service.unread() }) : ('notifications.bell' | t)">
      <span aria-hidden="true">🔔</span>
      @if (service.unread()) { <span class="count" aria-hidden="true">{{ service.unread() > 99 ? '99+' : service.unread() }}</span> }
    </a>
  `,
  styles: [`
    .bell { position: relative; display: inline-flex; align-items: center; justify-content: center; width: 40px; height: 40px;
            border-radius: 50%; text-decoration: none; font-size: 1.15rem; }
    .bell:hover, .bell:focus-visible { background: rgba(0, 0, 0, 0.06); }
    .count { position: absolute; top: 2px; right: 0; min-width: 18px; height: 18px; padding: 0 5px; border-radius: 9px;
             background: #b3261e; color: #fff; font-size: 0.7rem; font-weight: 700; line-height: 18px; text-align: center; }
  `],
})
export class NotificationBellComponent implements OnInit {
  protected readonly service = inject(NotificationsService);
  private readonly router = inject(Router);
  private readonly destroyRef = inject(DestroyRef);
  private readonly connectivity = inject(ConnectivityService);

  ngOnInit(): void {
    merge(interval(60_000).pipe(startWith(0)), this.router.events.pipe(filter((e) => e instanceof NavigationEnd)))
      .pipe(
        filter(() => this.connectivity.online()),
        switchMap(() => this.service.refreshUnread().pipe(catchError(() => EMPTY))),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe();
  }
}
