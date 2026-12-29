import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { RouterOutlet } from '@angular/router';
import { DEV_AUTH_ENABLED } from './core/auth/dev-auth';
import { PreferencesService } from './core/preferences/preferences.service';
import { TelegramService } from './core/telegram/telegram.service';

@Component({
  imports: [RouterOutlet],
  selector: 'app-root',
  styleUrl: './app.scss',
  templateUrl: './app.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class App {
  protected readonly telegram = inject(TelegramService);
  protected readonly devAuthEnabled = inject(DEV_AUTH_ENABLED);
  protected readonly preferences = inject(PreferencesService);
}
