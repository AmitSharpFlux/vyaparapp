import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import { ApiHealth } from './api-health.model';

@Injectable({ providedIn: 'root' })
export class ApiHealthService {
  private readonly httpClient = inject(HttpClient);

  getHealth(): Observable<ApiHealth> {
    return this.httpClient.get<ApiHealth>(`${environment.apiBaseUrl}/health`);
  }
}
