import { inject } from '@angular/core';import { CanActivateFn,Router } from '@angular/router';import { AuthenticationService } from '../auth/authentication.service';
export const authenticationGuard:CanActivateFn=()=>inject(AuthenticationService).accessToken()?true:inject(Router).createUrlTree(['/auth/login']);
