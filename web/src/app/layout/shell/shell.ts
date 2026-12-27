import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  computed,
  inject,
  signal,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { NavigationEnd, Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { filter } from 'rxjs';
import { TokenStore } from '../../core/auth/token-store';
import { TelegramService } from '../../core/telegram/telegram.service';

const START_PARAM_ROUTES: Record<string, string> = {
  summary: '/summary',
  dashboards: '/dashboards',
  assortment: '/assortment',
  stocks: '/stocks',
  ads: '/ads',
  funnel: '/dashboards/funnel',
  reviews: '/dashboards/reviews',
  search: '/dashboards/search',
  finance: '/dashboards/finance',
  supplies: '/dashboards/supplies',
  prices: '/dashboards/prices',
  reports: '/reports',
  costs: '/costs',
  ai: '/ai',
  settings: '/settings',
};

const NO_BACK_BUTTON_PATHS = new Set(['/', '', '/summary', '/dashboards', '/ai']);
const DASHBOARD_PATHS = new Set([
  '/assortment',
  '/stocks',
  '/ads',
  '/dashboards/funnel',
  '/dashboards/reviews',
  '/dashboards/search',
  '/dashboards/finance',
  '/dashboards/supplies',
  '/dashboards/prices',
]);

@Component({
  selector: 'app-shell',
  imports: [RouterOutlet, RouterLink, RouterLinkActive],
  templateUrl: './shell.html',
  styleUrl: './shell.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Shell {
  private readonly router = inject(Router);
  private readonly telegram = inject(TelegramService);
  private readonly destroyRef = inject(DestroyRef);
  private readonly tokens = inject(TokenStore);

  protected readonly username = computed(() => this.tokens.user()?.username ?? '');
  private readonly currentPath = signal(pathOf(this.router.url));
  protected readonly isDashboardSection = computed(() => {
    const path = this.currentPath();
    return path === '/dashboards' || DASHBOARD_PATHS.has(path);
  });

  constructor() {
    this.updateBackButton(this.router.url);
    this.router.events
      .pipe(
        filter((event): event is NavigationEnd => event instanceof NavigationEnd),
        takeUntilDestroyed(),
      )
      .subscribe((event) => {
        this.currentPath.set(pathOf(event.urlAfterRedirects));
        this.updateBackButton(event.urlAfterRedirects);
      });
    this.destroyRef.onDestroy(() => this.telegram.hideBackButton());
    this.navigateFromStartParam();
  }

  private updateBackButton(url: string): void {
    const path = pathOf(url);
    if (NO_BACK_BUTTON_PATHS.has(path)) {
      this.telegram.hideBackButton();
      return;
    }

    const target = DASHBOARD_PATHS.has(path) ? '/dashboards' : '/summary';
    this.telegram.showBackButton(() => {
      void this.router.navigateByUrl(target);
    });
  }

  private navigateFromStartParam(): void {
    const startParam = this.telegram.startParam();
    const target = startParam ? START_PARAM_ROUTES[startParam] : undefined;
    if (target && this.router.url === '/summary') {
      void this.router.navigateByUrl(target);
    }
  }
}

function pathOf(url: string): string {
  return url.split('?')[0] ?? '';
}
