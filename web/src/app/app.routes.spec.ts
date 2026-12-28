import { Location } from '@angular/common';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { vi } from 'vitest';
import { routes } from './app.routes';
import type { UserResponse } from './core/api/api.models';
import { TokenStore } from './core/auth/token-store';
import './core/telegram/telegram-web-app';
import { periodForPreset } from './shared/format/period';

describe('App routes', () => {
  let http: HttpTestingController;

  beforeEach(() => {
    window.Telegram = {
      WebApp: {
        initData: 'auth_date=1&hash=test',
        ready: vi.fn(),
        expand: vi.fn(),
        disableVerticalSwipes: vi.fn(),
        onEvent: vi.fn(),
        colorScheme: 'light',
        themeParams: {},
        BackButton: { show: vi.fn(), hide: vi.fn(), onClick: vi.fn(), offClick: vi.fn() },
      },
    };
    const user = signal<UserResponse | null>({
      id: 'user-1',
      username: 'tester',
      telegramUserId: 1,
    });
    TestBed.configureTestingModule({
      providers: [
        provideRouter(routes),
        provideHttpClient(),
        provideHttpClientTesting(),
        {
          provide: TokenStore,
          useValue: { user: user.asReadonly(), hasValidSession: () => true },
        },
      ],
    });
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => {
    delete window.Telegram;
    http.verify();
  });

  it('restores report filters from a deep link through the real app routes', async () => {
    const period = periodForPreset(7);
    const harness = await RouterTestingHarness.create(
      `/reports?from=${period.from}&to=${period.to}&type=ads&marketplace=wb&category=${encodeURIComponent('Футболки')}&sku=TSH-BASIC-01&campaign=701001`,
    );

    http.expectOne('/api/v1/reports').flush([]);
    const optionsRequest = http.expectOne((request) => request.url === '/api/v1/dashboard/ads');
    expect(optionsRequest.request.params.get('from')).toBe(period.from);
    expect(optionsRequest.request.params.get('to')).toBe(period.to);
    expect(optionsRequest.request.params.get('marketplace')).toBe('wb');
    optionsRequest.flush({
      categories: ['Футболки', 'Худи'],
      campaigns: [{ marketplace: 'wb', campaignId: '701001', campaignName: 'Поиск' }],
      bySku: [{ vendorCode: 'TSH-BASIC-01' }],
    });
    harness.detectChanges();

    const element = harness.fixture.nativeElement as HTMLElement;
    expect(element.querySelector<HTMLSelectElement>('.report-type-select')?.value).toBe('ads');
    expect(element.querySelector<HTMLSelectElement>('.report-category-select')?.value).toBe(
      'Футболки',
    );
    expect(element.querySelector<HTMLSelectElement>('.report-campaign-select')?.value).toBe(
      '701001',
    );
    expect(element.querySelector<HTMLInputElement>('.dashboard-filter-grid input')?.value).toBe(
      'TSH-BASIC-01',
    );
    const searchParams = new URLSearchParams(TestBed.inject(Location).path().split('?')[1] ?? '');
    expect(searchParams.get('type')).toBe('ads');
    expect(searchParams.get('category')).toBe('Футболки');
    harness.fixture.destroy();
  });
});
