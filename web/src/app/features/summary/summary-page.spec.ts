import { TestBed } from '@angular/core/testing';
import { SummaryPage } from './summary-page';

describe('SummaryPage', () => {
  it('renders the summary stub', async () => {
    await TestBed.configureTestingModule({
      imports: [SummaryPage],
    }).compileComponents();

    const fixture = TestBed.createComponent(SummaryPage);
    await fixture.whenStable();
    const text = (fixture.nativeElement as HTMLElement).textContent;

    expect(text).toContain('Сводка');
    expect(text).toContain('следующих спринтах');
  });
});
