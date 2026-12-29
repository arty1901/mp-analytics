import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { Subject, of } from 'rxjs';
import { vi } from 'vitest';
import { AuthService } from '../../core/auth/auth.service';
import { AccessDeniedPage } from './access-denied-page';

describe('AccessDeniedPage', () => {
  it('shows the message and retries authorization', async () => {
    const ensureAuthenticated = vi.fn().mockReturnValue(of(true));
    await TestBed.configureTestingModule({
      imports: [AccessDeniedPage],
      providers: [provideRouter([]), { provide: AuthService, useValue: { ensureAuthenticated } }],
    }).compileComponents();
    const router = TestBed.inject(Router);
    const navigate = vi.spyOn(router, 'navigateByUrl').mockResolvedValue(true);

    const fixture = TestBed.createComponent(AccessDeniedPage);
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;
    expect(element.textContent).toContain('Нет доступа');
    expect(element.textContent).toContain('список разрешённых пользователей');
    expect(element.textContent).not.toContain('allowlist');

    const button = element.querySelector('button') as HTMLButtonElement;
    button.click();
    await fixture.whenStable();

    expect(ensureAuthenticated).toHaveBeenCalledTimes(1);
    expect(navigate).toHaveBeenCalledWith('/summary');
  });

  it('shows an error hint when retry fails', async () => {
    const ensureAuthenticated = vi.fn().mockReturnValue(of(false));
    await TestBed.configureTestingModule({
      imports: [AccessDeniedPage],
      providers: [provideRouter([]), { provide: AuthService, useValue: { ensureAuthenticated } }],
    }).compileComponents();

    const fixture = TestBed.createComponent(AccessDeniedPage);
    await fixture.whenStable();
    (fixture.nativeElement as HTMLElement).querySelector('button')?.click();
    await fixture.whenStable();

    expect(fixture.nativeElement.textContent).toContain('Не удалось войти');
  });

  it('ignores a retry response after the page is destroyed', async () => {
    const result = new Subject<boolean>();
    const ensureAuthenticated = vi.fn().mockReturnValue(result.asObservable());
    await TestBed.configureTestingModule({
      imports: [AccessDeniedPage],
      providers: [provideRouter([]), { provide: AuthService, useValue: { ensureAuthenticated } }],
    }).compileComponents();
    const router = TestBed.inject(Router);
    const navigate = vi.spyOn(router, 'navigateByUrl').mockResolvedValue(true);
    const fixture = TestBed.createComponent(AccessDeniedPage);
    await fixture.whenStable();

    (fixture.nativeElement as HTMLElement).querySelector<HTMLButtonElement>('button')!.click();
    fixture.destroy();
    result.next(true);
    result.complete();

    expect(navigate).not.toHaveBeenCalled();
  });
});
