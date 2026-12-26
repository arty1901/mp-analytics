import { Routes } from '@angular/router';

export const routes: Routes = [
  {
    path: '',
    title: 'Сводка — MP Analytics',
    loadComponent: () =>
      import('./features/summary/summary-page').then((component) => component.SummaryPage),
  },
];
