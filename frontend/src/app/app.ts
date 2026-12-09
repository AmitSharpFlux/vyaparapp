import { Component } from '@angular/core';
import { RouterOutlet } from '@angular/router';
import { PwaStatusComponent } from './shared/layout/pwa-status/pwa-status.component';

@Component({
  imports: [RouterOutlet, PwaStatusComponent],
  selector: 'app-root',
  styleUrl: './app.scss',
  template: '<app-pwa-status /><router-outlet />',
})
export class App {}
