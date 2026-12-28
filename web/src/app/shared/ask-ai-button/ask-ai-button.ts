import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { RouterLink } from '@angular/router';
import type { MarketplaceValue } from '../../core/api/api.models';
import { buildAiContext } from './ai-context';

@Component({
  selector: 'app-ask-ai-button',
  imports: [MatButtonModule, RouterLink],
  templateUrl: './ask-ai-button.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class AskAiButton {
  readonly context = input.required<string>();
  readonly from = input<string | null>(null);
  readonly to = input<string | null>(null);
  readonly marketplace = input<MarketplaceValue | null>(null);
  readonly category = input<string | null>(null);
  readonly sku = input<string | null>(null);
  readonly warehouse = input<string | null>(null);
  readonly campaign = input<string | null>(null);

  protected readonly queryParams = computed<Record<string, string>>(() => {
    const params: Record<string, string> = {
      context: buildAiContext(this.context(), {
        category: this.category(),
        sku: this.sku(),
        warehouse: this.warehouse(),
        campaign: this.campaign(),
      }),
    };
    const from = this.from();
    const to = this.to();
    const marketplace = this.marketplace();
    if (from) {
      params['from'] = from;
    }

    if (to) {
      params['to'] = to;
    }

    if (marketplace) {
      params['marketplace'] = marketplace;
    }

    return params;
  });
}
