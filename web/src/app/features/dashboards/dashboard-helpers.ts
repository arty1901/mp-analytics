import type { MarketplaceValue } from '../../core/api/api.models';

export function shortDate(date: string): string {
  return `${date.slice(8, 10)}.${date.slice(5, 7)}`;
}

export function marketplaceLabel(marketplace: string | null): string {
  if (marketplace === 'wb') {
    return 'WB';
  }

  if (marketplace === 'ozon') {
    return 'Ozon';
  }

  if (!marketplace) {
    return 'Все';
  }

  return marketplace;
}

export function reportMarketplace(marketplace: string | null): MarketplaceValue | null {
  return marketplace === 'wb' || marketplace === 'ozon' ? marketplace : null;
}

export function uniqueOptions(options: string[], current: string): string[] {
  const normalized = options.filter((option) => option.trim().length > 0);
  if (current.trim().length > 0 && !normalized.includes(current)) {
    return [current, ...normalized];
  }

  return normalized;
}
