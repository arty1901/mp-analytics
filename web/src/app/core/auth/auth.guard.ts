import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { map, of, switchMap } from 'rxjs';
import { TelegramService } from '../telegram/telegram.service';
import { WorkspaceService } from '../workspace/workspace.service';
import { AuthService } from './auth.service';
import { DEV_AUTH_ENABLED } from './dev-auth';

export const authGuard: CanActivateFn = () => {
  const telegram = inject(TelegramService);
  if (!telegram.isMiniApp() && !inject(DEV_AUTH_ENABLED)) {
    return false;
  }

  const auth = inject(AuthService);
  const workspace = inject(WorkspaceService);
  const router = inject(Router);
  return auth.ensureAuthenticated().pipe(
    switchMap((authenticated) => {
      if (!authenticated) {
        return of(router.createUrlTree(['/error']));
      }
      return workspace
        .ensureLoaded()
        .pipe(map((ready) => (ready ? true : router.createUrlTree(['/error']))));
    }),
  );
};
