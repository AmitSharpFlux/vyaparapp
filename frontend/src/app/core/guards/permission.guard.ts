import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { catchError, map, of } from 'rxjs';
import { AuthenticationService } from '../auth/authentication.service';

/** Allows navigation only when the current user holds the permission (or any of them) in the active business. */
export function permissionGuard(...permissions: string[]): CanActivateFn {
  return () => {
    const auth = inject(AuthenticationService);
    const router = inject(Router);
    return auth.ensurePermissions().pipe(
      map((granted) => (permissions.some((code) => granted.has(code)) ? true : router.createUrlTree(['/']))),
      catchError(() => of(router.createUrlTree(['/']))),
    );
  };
}
