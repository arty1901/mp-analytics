import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { DashboardsHubPage } from './dashboards-hub-page';

describe('DashboardsHubPage', () => {
  it('renders links to all nine dashboards', () => {
    TestBed.configureTestingModule({
      imports: [DashboardsHubPage],
      providers: [provideRouter([])],
    });
    const fixture = TestBed.createComponent(DashboardsHubPage);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;

    expect(element.querySelector('h1')?.textContent).toContain('Дашборды');
    const links = Array.from(element.querySelectorAll<HTMLAnchorElement>('.dashboard-link-card'));
    expect(links).toHaveLength(9);
    expect(links.map((link) => link.getAttribute('href'))).toEqual([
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
    expect(
      links.map((link) => link.querySelector('.dashboard-link-title')?.textContent?.trim()),
    ).toEqual([
      'Ассортимент',
      'Стоки и OOS',
      'Реклама',
      'Воронка продаж',
      'Отзывы и вопросы',
      'Поиск и позиции',
      'Финансы',
      'Поставки',
      'Цены и конкуренты',
    ]);
  });
});
