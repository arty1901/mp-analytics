import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { DetailDrawer } from './detail-drawer';

@Component({
  imports: [DetailDrawer],
  template: `
    <button type="button" class="trigger" (click)="open.set(true)">Открыть</button>
    <app-detail-drawer
      [open]="open()"
      title="SKU TSH-01"
      subtitle="Wildberries · Одежда"
      (closed)="open.set(false)"
    >
      <p class="drawer-content">Детали записи</p>
    </app-detail-drawer>
  `,
})
class Host {
  readonly open = signal(false);
}

describe('DetailDrawer', () => {
  async function create() {
    await TestBed.configureTestingModule({ imports: [Host] }).compileComponents();
    const fixture = TestBed.createComponent(Host);
    fixture.detectChanges();
    return fixture;
  }

  it('renders dialog semantics, title, subtitle and projected content when open', async () => {
    const fixture = await create();
    const element = fixture.nativeElement as HTMLElement;
    expect(element.querySelector('[role="dialog"]')).toBeNull();

    fixture.componentInstance.open.set(true);
    fixture.detectChanges();
    await fixture.whenStable();

    const dialog = element.querySelector<HTMLElement>('[role="dialog"]')!;
    expect(dialog).not.toBeNull();
    expect(dialog.getAttribute('aria-modal')).toBe('true');
    expect(
      Array.from(dialog.parentElement?.children ?? []).filter((child) =>
        child.classList.contains('cdk-focus-trap-anchor'),
      ),
    ).toHaveLength(2);
    const titleId = dialog.getAttribute('aria-labelledby');
    expect(titleId).toBeTruthy();
    expect(dialog.querySelector(`#${titleId}`)?.textContent).toContain('SKU TSH-01');
    expect(dialog.textContent).toContain('Wildberries · Одежда');
    expect(dialog.querySelector('.drawer-content')?.textContent).toContain('Детали записи');
  });

  it('emits closed from the close button, backdrop and Escape, then restores focus', async () => {
    const fixture = await create();
    const element = fixture.nativeElement as HTMLElement;
    const trigger = element.querySelector<HTMLButtonElement>('.trigger')!;
    trigger.focus();
    trigger.click();
    fixture.detectChanges();
    await Promise.resolve();
    await new Promise((resolve) => setTimeout(resolve, 0));

    const dialog = element.querySelector<HTMLElement>('[role="dialog"]')!;
    const closeButton = dialog.querySelector<HTMLButtonElement>('.drawer-close')!;
    expect(document.activeElement).toBe(closeButton);

    closeButton.click();
    fixture.detectChanges();
    await fixture.whenStable();
    expect(element.querySelector('[role="dialog"]')).toBeNull();
    expect(document.activeElement).toBe(trigger);

    fixture.componentInstance.open.set(true);
    fixture.detectChanges();
    await fixture.whenStable();
    document.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape' }));
    fixture.detectChanges();
    await fixture.whenStable();
    expect(element.querySelector('[role="dialog"]')).toBeNull();

    fixture.componentInstance.open.set(true);
    fixture.detectChanges();
    await fixture.whenStable();
    element.querySelector<HTMLElement>('.drawer-backdrop')!.click();
    fixture.detectChanges();
    await fixture.whenStable();
    expect(element.querySelector('[role="dialog"]')).toBeNull();
  });
});
