import { A11yModule } from '@angular/cdk/a11y';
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
import { PreferencesService } from '../../core/preferences/preferences.service';
import { PAGE_RELOAD } from '../../core/workspace/page-reload';
import { WorkspaceService } from '../../core/workspace/workspace.service';
import { WorkspaceStore } from '../../core/workspace/workspace-store';
import { SavedViewsService, type SavedView } from '../../core/saved-views/saved-views.service';
import { TelegramService } from '../../core/telegram/telegram.service';
import { CommandPalette } from '../command-palette/command-palette';
import { NotificationsPanel } from '../notifications/notifications-panel';

const START_PARAM_ROUTES: Record<string, string> = {
  summary: '/overview',
  dashboards: '/analytics',
  analytics: '/analytics',
  assortment: '/analytics/assortment',
  stocks: '/analytics/stocks',
  ads: '/analytics/ads',
  funnel: '/analytics/funnel',
  reviews: '/analytics/reviews',
  search: '/analytics/search',
  finance: '/analytics/finance',
  supplies: '/analytics/supplies',
  prices: '/analytics/prices',
  explorer: '/explorer',
  reports: '/reports',
  views: '/views',
  costs: '/costs',
  ai: '/ai',
  settings: '/settings',
};

const NO_BACK_BUTTON_PATHS = new Set([
  '/',
  '',
  '/overview',
  '/summary',
  '/analytics',
  '/dashboards',
]);
const MAX_BACK_STACK = 50;

interface AnalyticsTemplate {
  readonly label: string;
  readonly link: string;
  readonly paths: readonly string[];
}

const ANALYTICS_TEMPLATES: readonly AnalyticsTemplate[] = [
  {
    label: 'Ассортимент',
    link: '/analytics/assortment',
    paths: ['/analytics/assortment', '/assortment'],
  },
  { label: 'Стоки и OOS', link: '/analytics/stocks', paths: ['/analytics/stocks', '/stocks'] },
  { label: 'Реклама', link: '/analytics/ads', paths: ['/analytics/ads', '/ads'] },
  {
    label: 'Воронка продаж',
    link: '/analytics/funnel',
    paths: ['/analytics/funnel', '/dashboards/funnel'],
  },
  {
    label: 'Отзывы и вопросы',
    link: '/analytics/reviews',
    paths: ['/analytics/reviews', '/dashboards/reviews'],
  },
  {
    label: 'Поиск и позиции',
    link: '/analytics/search',
    paths: ['/analytics/search', '/dashboards/search'],
  },
  {
    label: 'Финансы',
    link: '/analytics/finance',
    paths: ['/analytics/finance', '/dashboards/finance'],
  },
  {
    label: 'Поставки',
    link: '/analytics/supplies',
    paths: ['/analytics/supplies', '/dashboards/supplies'],
  },
  {
    label: 'Цены и конкуренты',
    link: '/analytics/prices',
    paths: ['/analytics/prices', '/dashboards/prices'],
  },
];
const DASHBOARD_PATHS = new Set(ANALYTICS_TEMPLATES.flatMap((template) => template.paths));
const MORE_PATHS = new Set(['/views', '/costs', '/ai', '/settings']);

interface Breadcrumb {
  readonly label: string;
  readonly link?: string;
}

type IconName =
  | 'overview'
  | 'analytics'
  | 'explorer'
  | 'reports'
  | 'views'
  | 'costs'
  | 'ai'
  | 'settings'
  | 'chevron'
  | 'search'
  | 'bell'
  | 'menu'
  | 'star'
  | 'close';

const ICON_PATHS: Record<IconName, string> = {
  overview: 'M4 13h6V4H4zM14 20h6v-9h-6zM4 20h6v-4H4zM14 4v4h6V4z',
  analytics: 'M4 19V5M4 19h16M8 15l3-4 3 2 4-5',
  explorer: 'M4 6h16M4 12h16M4 18h10',
  reports: 'M7 3h8l4 4v14H7zM15 3v4h4M10 12h6M10 16h6',
  views: 'M6 3h12v18l-6-4-6 4z',
  costs: 'M12 3v18M7 7h10M7 12h10M7 17h10',
  ai: 'M12 3l2.5 6.5L21 12l-6.5 2.5L12 21l-2.5-6.5L3 12l6.5-2.5z',
  settings:
    'M12 15a3 3 0 100-6 3 3 0 000 6zM19 12a7 7 0 00-.1-1.2l2-1.5-2-3.5-2.3.9a7 7 0 00-2-1.2L14.3 3h-4.6l-.3 2.5a7 7 0 00-2 1.2l-2.3-.9-2 3.5 2 1.5a7 7 0 000 2.4l-2 1.5 2 3.5 2.3-.9a7 7 0 002 1.2l.3 2.5h4.6l.3-2.5a7 7 0 002-1.2l2.3.9 2-3.5-2-1.5c.1-.4.1-.8.1-1.2z',
  chevron: 'M6 9l6 6 6-6',
  search: 'M11 18a7 7 0 100-14 7 7 0 000 14zM20 20l-3.5-3.5',
  bell: 'M18 8a6 6 0 10-12 0c0 7-3 7-3 9h18c0-2-3-2-3-9M10 21h4',
  menu: 'M4 6h16M4 12h16M4 18h16',
  star: 'M12 3l2.8 5.7 6.2.9-4.5 4.4 1.1 6.2L12 17.3 6.4 20.2l1.1-6.2L3 9.6l6.2-.9z',
  close: 'M6 6l12 12M18 6L6 18',
};

@Component({
  selector: 'app-shell',
  imports: [A11yModule, RouterOutlet, RouterLink, CommandPalette, NotificationsPanel],
  templateUrl: './shell.html',
  styleUrl: './shell.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Shell {
  private readonly router = inject(Router);
  private readonly telegram = inject(TelegramService);
  private readonly destroyRef = inject(DestroyRef);
  private readonly tokens = inject(TokenStore);
  private readonly preferences = inject(PreferencesService);
  private readonly savedViews = inject(SavedViewsService);
  private readonly workspaceService = inject(WorkspaceService);
  private readonly reloadPage = inject(PAGE_RELOAD);
  protected readonly workspaceStore = inject(WorkspaceStore);

  protected readonly iconPaths = ICON_PATHS;
  protected readonly analyticsTemplates = ANALYTICS_TEMPLATES;
  protected readonly username = computed(() => this.tokens.user()?.username ?? '');
  protected readonly workspaceName = computed(
    () => this.workspaceStore.currentMembership()?.name ?? 'MP Analytics',
  );
  protected readonly workspaceRole = computed(() => this.workspaceStore.role() ?? '');
  protected readonly workspaces = this.workspaceStore.memberships;
  protected readonly currentWorkspaceId = this.workspaceStore.currentWorkspaceId;
  protected readonly workspaceCreateName = signal('');
  protected readonly workspaceBusy = signal(false);
  protected readonly workspaceError = signal<string | null>(null);
  protected readonly userInitial = computed(
    () => this.username().trim().charAt(0).toUpperCase() || 'U',
  );
  protected readonly favoriteViews = computed(() => this.savedViews.favorites().slice(0, 5));
  protected readonly sidebarCollapsed = computed(() => this.preferences.sidebarCollapsed());
  protected readonly analyticsExpanded = signal(true);
  protected readonly workspaceMenuOpen = signal(false);
  protected readonly profileMenuOpen = signal(false);
  protected readonly notificationsOpen = signal(false);
  protected readonly commandOpen = signal(false);
  protected readonly mobileMoreOpen = signal(false);
  protected readonly mobileMenuOpen = signal(false);

  private readonly navigationStack: string[] = [];
  private readonly currentPath = signal(pathOf(this.router.url));
  protected readonly breadcrumbs = computed(() => breadcrumbsFor(this.currentPath()));
  protected readonly isOverviewActive = computed(() => {
    const path = this.currentPath();
    return path === '/overview' || path === '/summary';
  });
  protected readonly isAnalyticsActive = computed(() => {
    const path = this.currentPath();
    return path === '/analytics' || path === '/dashboards' || DASHBOARD_PATHS.has(path);
  });
  protected readonly isMoreActive = computed(() => MORE_PATHS.has(this.currentPath()));

  private readonly handleDocumentKeydown = (event: KeyboardEvent): void => {
    if ((event.ctrlKey || event.metaKey) && event.key.toLowerCase() === 'k') {
      event.preventDefault();
      if (this.commandOpen()) {
        this.commandOpen.set(false);
      } else {
        this.openCommandPalette();
      }
      return;
    }

    if (event.key === 'Escape') {
      this.closePopovers();
      this.mobileMoreOpen.set(false);
      this.mobileMenuOpen.set(false);
    }
  };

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
        const pathChanged = path !== this.currentPath();
        this.currentPath.set(path);
        this.syncStack(path);
        this.updateBackButton(event.urlAfterRedirects);
        this.closePopovers();
        this.mobileMoreOpen.set(false);
        this.mobileMenuOpen.set(false);
        if (pathChanged && typeof window !== 'undefined') {
          window.scrollTo(0, 0);
        }
      });

    document.addEventListener('keydown', this.handleDocumentKeydown);
    this.destroyRef.onDestroy(() => {
      document.removeEventListener('keydown', this.handleDocumentKeydown);
      this.telegram.hideBackButton();
    });
    this.navigateFromStartParam();
  }

  protected isPath(path: string): boolean {
    return this.currentPath() === path;
  }

  protected currentPathIsAnalytics(): boolean {
    const path = this.currentPath();
    return path === '/analytics' || path === '/dashboards';
  }

  protected isTemplateActive(template: AnalyticsTemplate): boolean {
    return template.paths.includes(this.currentPath());
  }

  protected toggleSidebar(): void {
    this.preferences.update({ sidebarCollapsed: !this.preferences.sidebarCollapsed() });
  }

  protected favoriteQueryParams(view: SavedView): Record<string, string> {
    return this.savedViews.resolveQueryParams(view);
  }

  protected toggleAnalytics(): void {
    this.analyticsExpanded.update((expanded) => !expanded);
  }

  protected toggleWorkspaceMenu(): void {
    const next = !this.workspaceMenuOpen();
    this.closePopovers();
    this.workspaceError.set(null);
    this.workspaceMenuOpen.set(next);
  }

  protected workspaceRoleLabel(role: string): string {
    switch (role) {
      case 'owner':
        return 'Владелец';
      case 'admin':
        return 'Администратор';
      case 'editor':
        return 'Редактор';
      case 'viewer':
        return 'Наблюдатель';
      default:
        return role;
    }
  }

  protected selectWorkspace(workspaceId: string): void {
    if (workspaceId === this.currentWorkspaceId()) {
      this.workspaceMenuOpen.set(false);
      return;
    }
    if (!this.workspaceService.selectWorkspace(workspaceId)) {
      return;
    }
    this.workspaceMenuOpen.set(false);
    this.reloadAfterWorkspaceChange();
  }

  protected onWorkspaceCreateInput(event: Event): void {
    this.workspaceCreateName.set((event.target as HTMLInputElement).value);
    this.workspaceError.set(null);
  }

  protected createWorkspace(event: Event): void {
    event.preventDefault();
    if (this.workspaceBusy()) {
      return;
    }
    const name = this.workspaceCreateName().trim();
    if (!name) {
      this.workspaceError.set('Укажите название рабочего пространства.');
      return;
    }
    this.workspaceBusy.set(true);
    this.workspaceError.set(null);
    this.workspaceService.createWorkspace(name).subscribe({
      next: () => {
        this.workspaceBusy.set(false);
        this.workspaceCreateName.set('');
        this.workspaceMenuOpen.set(false);
        this.reloadAfterWorkspaceChange();
      },
      error: () => {
        this.workspaceBusy.set(false);
        this.workspaceError.set('Не удалось создать рабочее пространство.');
      },
    });
  }

  private reloadAfterWorkspaceChange(): void {
    this.reloadPage();
  }

  protected toggleProfileMenu(): void {
    const next = !this.profileMenuOpen();
    this.closePopovers();
    this.profileMenuOpen.set(next);
  }

  protected toggleNotifications(): void {
    const next = !this.notificationsOpen();
    this.closePopovers();
    this.notificationsOpen.set(next);
  }

  protected closeNotifications(): void {
    this.notificationsOpen.set(false);
  }

  protected openCommandPalette(): void {
    this.closePopovers();
    this.commandOpen.set(true);
  }

  protected closeCommandPalette(): void {
    this.commandOpen.set(false);
  }

  protected openMobileMore(): void {
    this.closePopovers();
    this.mobileMoreOpen.set(true);
  }

  protected closeMobileMore(): void {
    this.mobileMoreOpen.set(false);
  }

  protected openMobileMenu(): void {
    this.mobileMenuOpen.set(true);
  }

  protected closeMobileMenu(): void {
    this.mobileMenuOpen.set(false);
  }

  private closePopovers(): void {
    this.workspaceMenuOpen.set(false);
    this.profileMenuOpen.set(false);
    this.notificationsOpen.set(false);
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

    return DASHBOARD_PATHS.has(path) ? '/analytics' : '/overview';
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
    const url = pathOf(this.router.url);
    if (target && (url === '/overview' || url === '/summary')) {
      if (target !== url) {
        void this.router.navigateByUrl(target);
      }
    }
  }
}

function pathOf(url: string): string {
  return url.split('?')[0] ?? '';
}

function breadcrumbsFor(path: string): Breadcrumb[] {
  if (path === '/overview' || path === '/summary') {
    return [{ label: 'Обзор' }];
  }
  if (path === '/analytics' || path === '/dashboards') {
    return [{ label: 'Аналитика' }];
  }
  const template = ANALYTICS_TEMPLATES.find((item) => item.paths.includes(path));
  if (template) {
    return [{ label: 'Аналитика', link: '/analytics' }, { label: template.label }];
  }
  switch (path) {
    case '/explorer':
      return [{ label: 'Таблицы данных' }];
    case '/reports':
      return [{ label: 'Отчёты' }];
    case '/views':
      return [{ label: 'Сохранённые представления' }];
    case '/costs':
      return [{ label: 'Себестоимость' }];
    case '/ai':
      return [{ label: 'ИИ-ассистент' }];
    case '/settings':
      return [{ label: 'Настройки' }];
    default:
      return [{ label: 'MP Analytics' }];
  }
}
