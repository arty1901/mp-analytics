import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  computed,
  inject,
  signal,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { NavigationEnd, Router, RouterLink, RouterOutlet } from '@angular/router';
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

const NO_BACK_BUTTON_PATHS = new Set(['/', '', '/summary', '/dashboards']);
const MAX_BACK_STACK = 50;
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

interface NavItem {
  readonly label: string;
  readonly link: string;
  readonly section?: 'dashboards';
}

const NAV_ITEMS: readonly NavItem[] = [
  { label: 'Сводка', link: '/summary' },
  { label: 'Дашборды', link: '/dashboards', section: 'dashboards' },
  { label: 'Отчёты', link: '/reports' },
  { label: 'Настройки', link: '/settings' },
  { label: 'ИИ', link: '/ai' },
];

@Component({
  selector: 'app-shell',
  imports: [RouterOutlet, RouterLink],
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
  protected readonly navItems = NAV_ITEMS;
  private readonly navigationStack: string[] = [];
  private readonly currentPath = signal(pathOf(this.router.url));
  protected readonly isDashboardSection = computed(() => {
    const path = this.currentPath();
    return path === '/dashboards' || DASHBOARD_PATHS.has(path);
  });

  protected isActive(item: NavItem): boolean {
    if (item.section === 'dashboards') {
      return this.isDashboardSection();
    }

    return this.currentPath() === item.link;
  }

  constructor() {
    const initialPath = pathOf(this.router.url);
    if (initialPath && initialPath !== '/') {
      this.navigationStack.push(initialPath);
    }

    this.updateBackButton(this.router.url);
    this.router.events
      .pipe(
        filter((event): event is NavigationEnd => event instanceof NavigationEnd),
        takeUntilDestroyed(),
      )
      .subscribe((event) => {
        const path = pathOf(event.urlAfterRedirects);
        this.currentPath.set(path);
        this.syncStack(path);
        this.updateBackButton(event.urlAfterRedirects);
      });
    this.destroyRef.onDestroy(() => this.telegram.hideBackButton());
    this.navigateFromStartParam();
  }

  private updateBackButton(url: string): void {
    const path = pathOf(url);
    const target = this.backTargetFor(path);
    if (!target) {
      this.telegram.hideBackButton();
      return;
    }

    this.telegram.showBackButton(() => {
      if (this.navigationStack.at(-1) === path) {
        this.navigationStack.pop();
      }
      void this.router.navigateByUrl(target);
    });
  }

  private backTargetFor(path: string): string | null {
    if (NO_BACK_BUTTON_PATHS.has(path)) {
      return null;
    }

    const previous = this.navigationStack.at(-2);
    if (previous && previous !== path && previous !== '/' && previous !== '') {
      return previous;
    }

    return DASHBOARD_PATHS.has(path) ? '/dashboards' : '/summary';
  }

  private syncStack(path: string): void {
    if (this.navigationStack.at(-1) === path) {
      return;
    }

    if (this.navigationStack.length >= 2 && this.navigationStack.at(-2) === path) {
      this.navigationStack.pop();
      return;
    }

    this.navigationStack.push(path);
    if (this.navigationStack.length > MAX_BACK_STACK) {
      this.navigationStack.shift();
    }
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
