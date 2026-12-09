import { HttpErrorResponse, HttpInterceptorFn, HttpResponse } from '@angular/common/http';
import { inject } from '@angular/core';
import { catchError, tap, throwError } from 'rxjs';
import { ConnectivityService } from './connectivity.service';

/** Keeps the online indicator honest: a request that cannot reach the server marks the app offline, the next answer online. */
export const connectivityInterceptor: HttpInterceptorFn = (request, next) => {
  const connectivity = inject(ConnectivityService);
  return next(request).pipe(
    tap((event) => {
      if (event instanceof HttpResponse) connectivity.reportReachable();
    }),
    catchError((error: unknown) => {
      if (error instanceof HttpErrorResponse) {
        if (error.status === 0) connectivity.reportUnreachable();
        else connectivity.reportReachable();
      }
      return throwError(() => error);
    }),
  );
};
