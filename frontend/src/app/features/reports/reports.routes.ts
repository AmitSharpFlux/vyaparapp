import { Routes } from '@angular/router';

export const reportRoutes: Routes = [
  {
    path: '',
    loadComponent: () => import('./report-catalogue/report-catalogue.component').then((m) => m.ReportCatalogueComponent),
    title: 'Reports | Vyapar',
  },
  {
    path: 'exports',
    loadComponent: () => import('./report-exports/report-exports.component').then((m) => m.ReportExportsComponent),
    title: 'My exports | Vyapar',
  },
  {
    path: ':key',
    loadComponent: () => import('./report-viewer/report-viewer.component').then((m) => m.ReportViewerComponent),
    title: 'Report | Vyapar',
  },
];
