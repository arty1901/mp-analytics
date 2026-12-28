import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { map } from 'rxjs';
import { TelegramService } from '../telegram/telegram.service';
import { AuthService } from './auth.service';
import { DEV_AUTH_ENABLED } from './dev-auth';

export const authGuard: CanActivateFn = () => {
  const telegram = inject(TelegramService);
  if (!telegram.isMiniApp() && !inject(DEV_AUTH_ENABLED)) {
    return false;
  }

  const auth = inject(AuthService);
  const router = inject(Router);
  return auth
    .ensureAuthenticated()
    .pipe(map((authenticated) => (authenticated ? true : router.createUrlTree(['/error']))));
};
