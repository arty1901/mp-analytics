import { ChangeDetectionStrategy, Component, DestroyRef, computed, inject } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { NavigationEnd, Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { filter } from 'rxjs';
import { TokenStore } from '../../core/auth/token-store';
import { TelegramService } from '../../core/telegram/telegram.service';

const START_PARAM_ROUTES = new Set([
  'summary',
  'dashboards',
  'assortment',
  'stocks',
  'ads',
  'reports',
  'ai',
  'settings',
]);

const NO_BACK_BUTTON_PATHS = new Set(['/', '', '/summary', '/dashboards', '/ai']);
const DASHBOARD_PATHS = new Set(['/assortment', '/stocks', '/ads']);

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

  constructor() {
    this.updateBackButton(this.router.url);
    this.router.events
      .pipe(
        filter((event): event is NavigationEnd => event instanceof NavigationEnd),
        takeUntilDestroyed(),
      )
      .subscribe((event) => this.updateBackButton(event.urlAfterRedirects));
    this.destroyRef.onDestroy(() => this.telegram.hideBackButton());
    this.navigateFromStartParam();
  }

  private updateBackButton(url: string): void {
    const path = url.split('?')[0];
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
    if (startParam && START_PARAM_ROUTES.has(startParam) && this.router.url === '/summary') {
      void this.router.navigateByUrl(`/${startParam}`);
    }
  }
}
