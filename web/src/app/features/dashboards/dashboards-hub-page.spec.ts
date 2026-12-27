import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { DashboardsHubPage } from './dashboards-hub-page';

describe('DashboardsHubPage', () => {
  it('renders links to all three dashboards', () => {
    TestBed.configureTestingModule({
      imports: [DashboardsHubPage],
      providers: [provideRouter([])],
    });
    const fixture = TestBed.createComponent(DashboardsHubPage);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;

    expect(element.querySelector('h1')?.textContent).toContain('Дашборды');
    const links = Array.from(element.querySelectorAll<HTMLAnchorElement>('.dashboard-link-card'));
    expect(links).toHaveLength(3);
    expect(links.map((link) => link.getAttribute('href'))).toEqual([
      '/assortment',
      '/stocks',
      '/ads',
    ]);
    expect(
      links.map((link) => link.querySelector('.dashboard-link-title')?.textContent?.trim()),
    ).toEqual(['Ассортимент', 'Стоки и OOS', 'Реклама']);
  });
});
