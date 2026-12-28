import { InjectionToken } from '@angular/core';
import { environment } from '../../../environments/environment';

export const DEV_AUTH_ENABLED = new InjectionToken<boolean>('DEV_AUTH_ENABLED', {
  providedIn: 'root',
  factory: () => environment.devAuth,
});
