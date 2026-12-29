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
      { path: '', pathMatch: 'full', redirectTo: 'overview' },
      { path: 'summary', pathMatch: 'full', redirectTo: 'overview' },
      {
        path: 'overview',
        title: 'Обзор — MP Analytics',
        loadComponent: () =>
          import('./features/summary/summary-page').then((component) => component.SummaryPage),
      },
      {
        path: 'analytics',
        title: 'Аналитика — MP Analytics',
        loadComponent: () =>
          import('./features/analytics/analytics-page').then(
            (component) => component.AnalyticsPage,
          ),
      },
      {
        path: 'analytics/assortment',
        title: 'Ассортимент — MP Analytics',
        loadComponent: () =>
          import('./features/dashboards/assortment-page').then(
            (component) => component.AssortmentPage,
          ),
      },
      {
        path: 'analytics/stocks',
        title: 'Стоки и OOS — MP Analytics',
        loadComponent: () =>
          import('./features/dashboards/stocks-page').then((component) => component.StocksPage),
      },
      {
        path: 'analytics/ads',
        title: 'Реклама — MP Analytics',
        loadComponent: () =>
          import('./features/dashboards/ads-page').then((component) => component.AdsPage),
      },
      {
        path: 'analytics/funnel',
        title: 'Воронка продаж — MP Analytics',
        loadComponent: () =>
          import('./features/dashboards/funnel-page').then((component) => component.FunnelPage),
      },
      {
        path: 'analytics/reviews',
        title: 'Отзывы и вопросы — MP Analytics',
        loadComponent: () =>
          import('./features/dashboards/reviews-page').then((component) => component.ReviewsPage),
      },
      {
        path: 'analytics/search',
        title: 'Поиск и позиции — MP Analytics',
        loadComponent: () =>
          import('./features/dashboards/search-page').then((component) => component.SearchPage),
      },
      {
        path: 'analytics/finance',
        title: 'Финансы — MP Analytics',
        loadComponent: () =>
          import('./features/dashboards/finance-page').then((component) => component.FinancePage),
      },
      {
        path: 'analytics/supplies',
        title: 'Поставки — MP Analytics',
        loadComponent: () =>
          import('./features/dashboards/supplies-page').then((component) => component.SuppliesPage),
      },
      {
        path: 'analytics/prices',
        title: 'Цены и конкуренты — MP Analytics',
        loadComponent: () =>
          import('./features/dashboards/prices-page').then((component) => component.PricesPage),
      },
      { path: 'assortment', pathMatch: 'full', redirectTo: 'analytics/assortment' },
      { path: 'stocks', pathMatch: 'full', redirectTo: 'analytics/stocks' },
      { path: 'ads', pathMatch: 'full', redirectTo: 'analytics/ads' },
      { path: 'dashboards', pathMatch: 'full', redirectTo: 'analytics' },
      { path: 'dashboards/funnel', pathMatch: 'full', redirectTo: 'analytics/funnel' },
      { path: 'dashboards/reviews', pathMatch: 'full', redirectTo: 'analytics/reviews' },
      { path: 'dashboards/search', pathMatch: 'full', redirectTo: 'analytics/search' },
      { path: 'dashboards/finance', pathMatch: 'full', redirectTo: 'analytics/finance' },
      { path: 'dashboards/supplies', pathMatch: 'full', redirectTo: 'analytics/supplies' },
      { path: 'dashboards/prices', pathMatch: 'full', redirectTo: 'analytics/prices' },
      {
        path: 'explorer',
        title: 'Таблицы данных — MP Analytics',
        loadComponent: () =>
          import('./features/explorer/explorer-page').then((component) => component.ExplorerPage),
      },
      {
        path: 'views',
        title: 'Сохранённые представления — MP Analytics',
        loadComponent: () =>
          import('./features/saved-views/saved-views-page').then(
            (component) => component.SavedViewsPage,
          ),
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
        title: 'ИИ-ассистент — MP Analytics',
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
