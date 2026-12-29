import { AfterViewInit, Directive, ElementRef, OnDestroy, inject } from '@angular/core';

const HINT_SELECTOR = '.dashboard-table-hint, .table-scroll-hint';

@Directive({
  selector: '[appScrollHint]',
})
export class ScrollHintDirective implements AfterViewInit, OnDestroy {
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private hint: HTMLElement | null = null;
  private resizeObserver: ResizeObserver | null = null;
  private mutationObserver: MutationObserver | null = null;

  ngAfterViewInit(): void {
    const host = this.host.nativeElement;
    const previous = host.previousElementSibling;
    this.hint =
      previous instanceof HTMLElement && previous.matches(HINT_SELECTOR) ? previous : null;

    this.syncHint();
    if (typeof ResizeObserver !== 'undefined') {
      this.resizeObserver = new ResizeObserver(() => this.syncHint());
      this.observeResizeTargets();
    }
    if (typeof MutationObserver !== 'undefined') {
      this.mutationObserver = new MutationObserver(() => {
        this.observeResizeTargets();
        this.syncHint();
      });
      this.mutationObserver.observe(host, { childList: true, subtree: true });
    }
  }

  ngOnDestroy(): void {
    this.hint?.classList.remove('is-visible');
    this.resizeObserver?.disconnect();
    this.mutationObserver?.disconnect();
  }

  private observeResizeTargets(): void {
    if (!this.resizeObserver) {
      return;
    }

    const host = this.host.nativeElement;
    this.resizeObserver.observe(host);
    for (const table of host.querySelectorAll('table')) {
      this.resizeObserver.observe(table);
    }
  }

  private syncHint(): void {
    if (!this.hint) {
      return;
    }

    const host = this.host.nativeElement;
    this.hint.classList.toggle('is-visible', host.scrollWidth > host.clientWidth + 1);
  }
}
