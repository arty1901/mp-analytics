import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { SavedViewsService } from '../../core/saved-views/saved-views.service';
import { SaveViewButton } from './save-view-button';

describe('SaveViewButton', () => {
  beforeEach(() => {
    localStorage.clear();
    TestBed.resetTestingModule();
    TestBed.configureTestingModule({ providers: [provideRouter([])] });
  });

  afterEach(() => {
    localStorage.clear();
  });

  async function create() {
    await TestBed.configureTestingModule({
      imports: [SaveViewButton],
      providers: [provideRouter([])],
    }).compileComponents();
    const fixture = TestBed.createComponent(SaveViewButton);
    fixture.componentRef.setInput('section', 'analytics');
    fixture.componentRef.setInput('route', '/analytics');
    fixture.componentRef.setInput('queryParams', { metric: 'gmvBought', groupBy: 'category' });
    fixture.componentRef.setInput('dataset', 'summary');
    fixture.componentRef.setInput('metricIds', ['gmvBought']);
    fixture.componentRef.setInput('groupBy', 'category');
    fixture.componentRef.setInput('chartType', 'bar');
    fixture.detectChanges();
    return fixture;
  }

  it('opens the dialog, stores a saved view and shows confirmation', async () => {
    const fixture = await create();
    const element = fixture.nativeElement as HTMLElement;
    element.querySelector<HTMLButtonElement>('.save-view-button')!.click();
    fixture.detectChanges();
    await fixture.whenStable();

    const dialog = element.querySelector<HTMLElement>('[role="dialog"]')!;
    expect(dialog).not.toBeNull();
    const nameInput = dialog.querySelector<HTMLInputElement>('.saved-view-name')!;
    nameInput.value = 'Мой анализ';
    nameInput.dispatchEvent(new Event('input'));
    dialog.querySelector<HTMLFormElement>('form')!.dispatchEvent(new Event('submit'));
    fixture.detectChanges();

    const service = TestBed.inject(SavedViewsService);
    expect(service.views()).toHaveLength(1);
    expect(service.views()[0]).toMatchObject({
      name: 'Мой анализ',
      section: 'analytics',
      route: '/analytics',
      queryParams: { metric: 'gmvBought', groupBy: 'category' },
      dataset: 'summary',
      metricIds: ['gmvBought'],
      groupBy: 'category',
      chartType: 'bar',
      favorites: false,
      periodMode: 'relative',
    });
    expect(element.querySelector('.save-view-status')?.textContent).toContain(
      'Представление «Мой анализ» сохранено',
    );
    expect(element.querySelector('.save-view-status a')?.getAttribute('href')).toBe('/views');
    expect(element.querySelector('[role="dialog"]')).toBeNull();
  });

  it('closes the dialog without saving when cancelled', async () => {
    const fixture = await create();
    const element = fixture.nativeElement as HTMLElement;
    element.querySelector<HTMLButtonElement>('.save-view-button')!.click();
    fixture.detectChanges();
    await fixture.whenStable();
    element.querySelector<HTMLButtonElement>('.saved-view-cancel')!.click();
    fixture.detectChanges();

    expect(element.querySelector('[role="dialog"]')).toBeNull();
    expect(TestBed.inject(SavedViewsService).views()).toEqual([]);
  });
});
