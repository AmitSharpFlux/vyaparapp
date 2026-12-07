import { AsyncPipe, DatePipe, KeyValuePipe, TitleCasePipe } from '@angular/common';
import { Component, inject } from '@angular/core';
import { catchError, map, of, startWith } from 'rxjs';
import { ApiHealthService } from '../../core/services/api-health.service';

@Component({
  selector: 'app-dashboard',
  imports: [AsyncPipe, DatePipe, KeyValuePipe, TitleCasePipe],
  templateUrl: './dashboard.component.html',
  styleUrl: './dashboard.component.scss',
})
export class DashboardComponent {
  private readonly apiHealthService = inject(ApiHealthService);

  protected readonly healthState$ = this.apiHealthService.getHealth().pipe(
    map((health) => ({ health, loading: false, connectionError: false })),
    startWith({ health: null, loading: true, connectionError: false }),
    catchError(() => of({ health: null, loading: false, connectionError: true })),
  );
}
