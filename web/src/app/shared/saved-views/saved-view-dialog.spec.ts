import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { SavedViewDialog, type SavedViewFormValue } from './saved-view-dialog';

@Component({
  imports: [SavedViewDialog],
  template: `
    <button type="button" class="trigger" (click)="open.set(true)">Открыть</button>
    <app-saved-view-dialog
      [open]="open()"
      title="Сохранить представление"
      initialName="GMV"
      initialDescription="Описание"
      [initialFavorite]="true"
      (closed)="open.set(false)"
      (submitted)="last.set($event)"
    />
  `,
})
class Host {
  readonly open = signal(false);
  readonly last = signal<SavedViewFormValue | null>(null);
}

describe('SavedViewDialog', () => {
  async function create() {
    await TestBed.configureTestingModule({ imports: [Host] }).compileComponents();
    const fixture = TestBed.createComponent(Host);
    fixture.detectChanges();
    return fixture;
  }

  it('prefills values and emits a trimmed form value on submit', async () => {
    const fixture = await create();
    const element = fixture.nativeElement as HTMLElement;
    const trigger = element.querySelector<HTMLButtonElement>('.trigger')!;
    trigger.focus();
    trigger.click();
    fixture.detectChanges();
    await fixture.whenStable();

    const dialog = element.querySelector<HTMLElement>('[role="dialog"]')!;
    expect(
      Array.from(dialog.parentElement?.children ?? []).filter((child) =>
        child.classList.contains('cdk-focus-trap-anchor'),
      ),
    ).toHaveLength(2);
    const nameInput = dialog.querySelector<HTMLInputElement>('.saved-view-name')!;
    const description = dialog.querySelector<HTMLTextAreaElement>('.saved-view-description')!;
    const favorite = dialog.querySelector<HTMLInputElement>('.saved-view-favorite')!;
    expect(
      Array.from(dialog.querySelectorAll<HTMLOptionElement>('.saved-view-period-mode option')).map(
        (option) => option.textContent?.trim(),
      ),
    ).toEqual(['Относительный (пересчитывается при открытии)', 'Фиксированные даты']);
    expect(nameInput.value).toBe('GMV');
    expect(description.value).toBe('Описание');
    expect(favorite.checked).toBe(true);

    nameInput.value = '  Прибыль по категориям  ';
    nameInput.dispatchEvent(new Event('input'));
    description.value = '  Новое описание  ';
    description.dispatchEvent(new Event('input'));
    favorite.checked = false;
    favorite.dispatchEvent(new Event('change'));
    dialog.querySelector<HTMLFormElement>('form')!.dispatchEvent(new Event('submit'));
    fixture.detectChanges();

    expect(fixture.componentInstance.last()).toEqual({
      name: 'Прибыль по категориям',
      description: 'Новое описание',
      favorites: false,
      periodMode: 'relative',
    });
  });

  it('validates an empty name and closes on cancel or Escape', async () => {
    const fixture = await create();
    const element = fixture.nativeElement as HTMLElement;
    const trigger = element.querySelector<HTMLButtonElement>('.trigger')!;
    trigger.focus();
    trigger.click();
    fixture.detectChanges();
    await fixture.whenStable();
    const dialog = element.querySelector<HTMLElement>('[role="dialog"]')!;
    const nameInput = dialog.querySelector<HTMLInputElement>('.saved-view-name')!;
    nameInput.value = '   ';
    nameInput.dispatchEvent(new Event('input'));
    dialog.querySelector<HTMLFormElement>('form')!.dispatchEvent(new Event('submit'));
    fixture.detectChanges();

    expect(fixture.componentInstance.last()).toBeNull();
    expect(dialog.querySelector('.field-error')?.textContent).toContain('Укажите название');
    expect(nameInput.getAttribute('aria-invalid')).toBe('true');

    dialog.querySelector<HTMLButtonElement>('.saved-view-cancel')!.click();
    fixture.detectChanges();
    expect(element.querySelector('[role="dialog"]')).toBeNull();
    expect(document.activeElement).toBe(trigger);

    fixture.componentInstance.open.set(true);
    fixture.detectChanges();
    await fixture.whenStable();
    document.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape' }));
    fixture.detectChanges();
    await fixture.whenStable();
    expect(element.querySelector('[role="dialog"]')).toBeNull();
  });
});
