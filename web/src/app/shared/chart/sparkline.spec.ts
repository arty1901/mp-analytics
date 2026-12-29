import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { Sparkline } from './sparkline';

@Component({
  imports: [Sparkline],
  template: `<app-sparkline [values]="values()" [tone]="tone()" [ariaLabel]="ariaLabel()" />`,
})
class Host {
  readonly values = signal<(number | null)[]>([]);
  readonly tone = signal<'accent' | 'positive' | 'negative'>('accent');
  readonly ariaLabel = signal('');
}

describe('Sparkline', () => {
  async function createHost(initial: {
    values: (number | null)[];
    tone?: 'accent' | 'positive' | 'negative';
    ariaLabel?: string;
  }) {
    await TestBed.configureTestingModule({ imports: [Host] }).compileComponents();
    const fixture = TestBed.createComponent(Host);
    fixture.componentInstance.values.set(initial.values);
    fixture.componentInstance.tone.set(initial.tone ?? 'accent');
    fixture.componentInstance.ariaLabel.set(initial.ariaLabel ?? '');
    fixture.detectChanges();
    return fixture;
  }

  it('renders an SVG polyline for finite values', async () => {
    const fixture = await createHost({ values: [1, 2, 3] });
    const svg = (fixture.nativeElement as HTMLElement).querySelector('svg');
    const polyline = svg?.querySelector('polyline');

    expect(svg).not.toBeNull();
    expect(polyline?.getAttribute('points')).toBeTruthy();
    expect(polyline?.getAttribute('points')?.split(' ')).toHaveLength(3);
  });

  it('skips null values and exposes an accessible label only when provided', async () => {
    const fixture = await createHost({
      values: [10, null, 20, 15],
      tone: 'positive',
      ariaLabel: 'Динамика GMV',
    });
    const element = fixture.nativeElement as HTMLElement;
    const svg = element.querySelector('svg');

    expect(svg?.getAttribute('role')).toBe('img');
    expect(svg?.getAttribute('aria-label')).toBe('Динамика GMV');
    expect(svg?.querySelector('polyline')?.getAttribute('points')?.split(' ')).toHaveLength(3);
    expect(svg?.classList.contains('tone-positive')).toBe(true);

    fixture.componentInstance.ariaLabel.set('');
    fixture.detectChanges();
    expect(element.querySelector('svg')?.getAttribute('aria-hidden')).toBe('true');
    expect(element.querySelector('svg')?.getAttribute('aria-label')).toBeNull();
  });

  it('renders an empty placeholder when no finite values exist', async () => {
    const fixture = await createHost({ values: [null, null] });
    const element = fixture.nativeElement as HTMLElement;

    expect(element.querySelector('svg')).toBeNull();
    expect(element.querySelector('.sparkline-empty')?.textContent).toContain('—');
  });

  it('keeps a flat series visible at mid-height', async () => {
    const fixture = await createHost({ values: [5, 5, 5] });
    const points = fixture.nativeElement
      .querySelector('polyline')
      ?.getAttribute('points')
      ?.split(' ')
      .map((point: string) => Number(point.split(',')[1]));

    expect(points?.every((y: number) => Number.isFinite(y) && y === 16)).toBe(true);
  });
});
