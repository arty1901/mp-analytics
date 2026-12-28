import { TestBed } from '@angular/core/testing';
import { createTablePager, ShowMore } from './show-more';

describe('ShowMore', () => {
  it('renders nothing for short lists and expands longer ones', () => {
    TestBed.configureTestingModule({ imports: [ShowMore] });
    const fixture = TestBed.createComponent(ShowMore);
    fixture.componentRef.setInput('shown', 20);
    fixture.componentRef.setInput('total', 20);
    fixture.detectChanges();
    expect((fixture.nativeElement as HTMLElement).textContent?.trim()).toBe('');

    const emitted: number[] = [];
    fixture.componentInstance.showMore.subscribe(() => emitted.push(1));
    fixture.componentRef.setInput('total', 45);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    expect(element.querySelector('[role="status"]')?.textContent).toContain('Показано 20 из 45');
    const button = element.querySelector<HTMLButtonElement>('button')!;
    expect(button.textContent).toContain('Показать ещё 20');
    button.click();
    expect(emitted).toHaveLength(1);

    fixture.componentRef.setInput('shown', 45);
    fixture.detectChanges();
    expect(element.querySelector('button')).toBeNull();
    expect(element.querySelector('[role="status"]')?.textContent).toContain('Показано 45 из 45');
  });

  it('creates a table pager that slices rows and resets', () => {
    const pager = createTablePager(2);
    const rows = [1, 2, 3, 4, 5];

    expect(pager.slice(rows)).toEqual([1, 2]);
    pager.showMore();
    expect(pager.shown()).toBe(4);
    expect(pager.slice(rows)).toEqual([1, 2, 3, 4]);
    pager.reset();
    expect(pager.shown()).toBe(2);
  });
});
