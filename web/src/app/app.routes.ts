import { Routes } from '@angular/router';
import { authGuard } from './core/auth/auth.guard';

export const routes: Routes = [
  {
    path: 'error',
    title: 'Нет доступа — MP Analytics',
    loadComponent: () =>
      import('./features/access-denied/access-denied-page').then(
        (component) => component.AccessDeniedPage,
      ),
  },
  {
    path: '',
    loadComponent: () => import('./layout/shell/shell').then((component) => component.Shell),
    canActivate: [authGuard],
    children: [
      { path: '', pathMatch: 'full', redirectTo: 'summary' },
      {
        path: 'summary',
        title: 'Сводка — MP Analytics',
        loadComponent: () =>
          import('./features/summary/summary-page').then((component) => component.SummaryPage),
      },
      {
        path: 'reports',
        title: 'Отчёты — MP Analytics',
        loadComponent: () =>
          import('./features/reports/reports-page').then((component) => component.ReportsPage),
      },
      {
        path: 'settings',
        title: 'Настройки — MP Analytics',
        loadComponent: () =>
          import('./features/settings/settings-page').then((component) => component.SettingsPage),
      },
    ],
  },
  { path: '**', redirectTo: '' },
];
