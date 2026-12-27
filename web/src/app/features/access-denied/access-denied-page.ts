import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { AuthService } from '../../core/auth/auth.service';

@Component({
  selector: 'app-access-denied-page',
  imports: [MatButtonModule, MatCardModule],
  templateUrl: './access-denied-page.html',
  styleUrl: './access-denied-page.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class AccessDeniedPage {
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);

  protected readonly retrying = signal(false);
  protected readonly failed = signal(false);

  protected retry(): void {
    this.retrying.set(true);
    this.failed.set(false);
    this.auth.ensureAuthenticated().subscribe({
      next: (authenticated) => {
        this.retrying.set(false);
        if (authenticated) {
          void this.router.navigateByUrl('/summary');
        } else {
          this.failed.set(true);
        }
      },
      error: () => {
        this.retrying.set(false);
        this.failed.set(true);
      },
    });
  }
}
