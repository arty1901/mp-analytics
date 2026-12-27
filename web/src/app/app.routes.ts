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
        path: 'dashboards',
        title: 'Дашборды — MP Analytics',
        loadComponent: () =>
          import('./features/dashboards/dashboards-hub-page').then(
            (component) => component.DashboardsHubPage,
          ),
      },
      {
        path: 'assortment',
        title: 'Ассортимент — MP Analytics',
        loadComponent: () =>
          import('./features/dashboards/assortment-page').then(
            (component) => component.AssortmentPage,
          ),
      },
      {
        path: 'stocks',
        title: 'Стоки и OOS — MP Analytics',
        loadComponent: () =>
          import('./features/dashboards/stocks-page').then((component) => component.StocksPage),
      },
      {
        path: 'ads',
        title: 'Реклама — MP Analytics',
        loadComponent: () =>
          import('./features/dashboards/ads-page').then((component) => component.AdsPage),
      },
      {
        path: 'dashboards/funnel',
        title: 'Воронка продаж — MP Analytics',
        loadComponent: () =>
          import('./features/dashboards/funnel-page').then((component) => component.FunnelPage),
      },
      {
        path: 'dashboards/reviews',
        title: 'Отзывы и вопросы — MP Analytics',
        loadComponent: () =>
          import('./features/dashboards/reviews-page').then((component) => component.ReviewsPage),
      },
      {
        path: 'dashboards/search',
        title: 'Поиск и позиции — MP Analytics',
        loadComponent: () =>
          import('./features/dashboards/search-page').then((component) => component.SearchPage),
      },
      {
        path: 'dashboards/finance',
        title: 'Финансы — MP Analytics',
        loadComponent: () =>
          import('./features/dashboards/finance-page').then((component) => component.FinancePage),
      },
      {
        path: 'dashboards/supplies',
        title: 'Поставки — MP Analytics',
        loadComponent: () =>
          import('./features/dashboards/supplies-page').then((component) => component.SuppliesPage),
      },
      {
        path: 'dashboards/prices',
        title: 'Цены и конкуренты — MP Analytics',
        loadComponent: () =>
          import('./features/dashboards/prices-page').then((component) => component.PricesPage),
      },
      {
        path: 'reports',
        title: 'Отчёты — MP Analytics',
        loadComponent: () =>
          import('./features/reports/reports-page').then((component) => component.ReportsPage),
      },
      {
        path: 'costs',
        title: 'Себестоимость — MP Analytics',
        loadComponent: () =>
          import('./features/costs/costs-page').then((component) => component.CostsPage),
      },
      {
        path: 'ai',
        title: 'ИИ — MP Analytics',
        loadComponent: () =>
          import('./features/ai/ai-chat-page').then((component) => component.AiChatPage),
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
