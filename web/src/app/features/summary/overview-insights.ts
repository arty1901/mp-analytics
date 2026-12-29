import type { DailyMetrics, SummaryResponse } from '../../core/api/api.models';
import { percentChange } from '../../shared/format/percent-change';

export type KpiKey =
  'gmvOrdered' | 'gmvBought' | 'grossProfit' | 'orders' | 'averageCheck' | 'cogs';

export type KpiValueFormat = 'money' | 'count';
export type InsightTone = 'positive' | 'negative' | 'neutral';

export interface KpiCardModel {
  key: KpiKey;
  label: string;
  format: KpiValueFormat;
  value: number;
  deltaAbs: number;
  deltaPercent: number | null;
  tone: InsightTone;
  sparkline: (number | null)[];
  formula: string;
  partial: boolean;
  partialNote: string | null;
}

export type ImportantChangeSeverity = 'critical' | 'warning' | 'info';
export type ImportantChangeKind =
  'zero-sales' | 'cogs-incomplete' | 'metric-change' | 'not-available';

export interface ImportantChange {
  id: string;
  kind: ImportantChangeKind;
  severity: ImportantChangeSeverity;
  title: string;
  description: string;
  metric?: KpiKey;
  deltaPercent?: number | null;
  link?: string;
  queryParams?: Record<string, string>;
}

const CHANGE_THRESHOLD_PERCENT = 15;

interface KpiDefinition {
  key: KpiKey;
  label: string;
  shortLabel: string;
  format: KpiValueFormat;
  formula: string;
  inverse?: boolean;
}

const KPI_DEFINITIONS: readonly KpiDefinition[] = [
  {
    key: 'gmvOrdered',
    label: 'GMV заказанный, ₽',
    shortLabel: 'GMV заказанный',
    format: 'money',
    formula: 'Сумма заказанных товаров за период',
  },
  {
    key: 'gmvBought',
    label: 'GMV выкупленный, ₽',
    shortLabel: 'GMV выкупленный',
    format: 'money',
    formula: 'Сумма выкупленных заказов',
  },
  {
    key: 'grossProfit',
    label: 'Валовая прибыль, ₽',
    shortLabel: 'Валовая прибыль',
    format: 'money',
    formula: 'GMV выкупленный − COGS',
  },
  {
    key: 'orders',
    label: 'Заказы, шт.',
    shortLabel: 'Заказы',
    format: 'count',
    formula: 'Количество заказов за период',
  },
  {
    key: 'averageCheck',
    label: 'Средний чек, ₽',
    shortLabel: 'Средний чек',
    format: 'money',
    formula: 'GMV заказанный / заказы',
  },
  {
    key: 'cogs',
    label: 'Себестоимость, ₽',
    shortLabel: 'Себестоимость',
    format: 'money',
    formula: 'Себестоимость выкупленных единиц',
    inverse: true,
  },
];

export function buildKpiCards(summary: SummaryResponse): KpiCardModel[] {
  return KPI_DEFINITIONS.map((definition) => {
    const value = summary.current[definition.key];
    const previous = summary.previous[definition.key];
    const deltaAbs = value - previous;
    const deltaPercent = percentChange(value, previous);
    const partial = definition.key === 'cogs' && !summary.current.cogsComplete;
    return {
      key: definition.key,
      label: definition.label,
      format: definition.format,
      value,
      deltaAbs,
      deltaPercent,
      tone: toneFor(definition, deltaPercent),
      sparkline: buildSparkline(summary.series, definition.key),
      formula: definition.formula,
      partial,
      partialNote: partial ? `${summary.current.unitsWithoutCost} ед. без себестоимости` : null,
    };
  });
}

export function detectImportantChanges(summary: SummaryResponse): ImportantChange[] {
  const changes: ImportantChange[] = [];
  const current = summary.current;
  const zeroSales =
    current.gmvOrdered === 0 &&
    current.gmvBought === 0 &&
    current.orders === 0 &&
    current.buyouts === 0;

  if (zeroSales) {
    changes.push({
      id: 'zero-sales',
      kind: 'zero-sales',
      severity: 'critical',
      title: 'Нет продаж за период',
      description: 'GMV, заказы и выкупы равны нулю — проверьте подключение и синхронизацию.',
      link: '/settings',
      queryParams: { section: 'workspace' },
    });
  }

  const cogsPartial = !current.cogsComplete || current.unitsWithoutCost > 0;
  if (cogsPartial) {
    changes.push({
      id: 'cogs-incomplete',
      kind: 'cogs-incomplete',
      severity: 'warning',
      title: 'Неполная себестоимость',
      description: `Без себестоимости: ${current.unitsWithoutCost} ед. Валовая прибыль и маржа могут быть завышены.`,
      link: '/costs',
    });
  }

  if (!zeroSales) {
    for (const definition of KPI_DEFINITIONS) {
      if (definition.key === 'cogs' && cogsPartial) {
        continue;
      }
      const deltaPercent = percentChange(current[definition.key], summary.previous[definition.key]);
      if (deltaPercent === null || Math.abs(deltaPercent) < CHANGE_THRESHOLD_PERCENT) {
        continue;
      }
      const queryParams: Record<string, string> = {
        metric: definition.key,
        from: summary.from,
        to: summary.to,
      };
      if (summary.marketplace) {
        queryParams['marketplace'] = summary.marketplace;
      }
      changes.push({
        id: `metric-change:${definition.key}`,
        kind: 'metric-change',
        severity: deltaPercent < 0 ? 'warning' : 'info',
        title: `${deltaPercent > 0 ? 'Рост' : 'Снижение'}: ${definition.shortLabel}`,
        description: 'Изменение к предыдущему периоду превысило порог 15 %.',
        metric: definition.key,
        deltaPercent,
        link: '/analytics',
        queryParams,
      });
    }
  }

  for (const metric of summary.notAvailable) {
    changes.push({
      id: `not-available:${metric.code}`,
      kind: 'not-available',
      severity: 'info',
      title: `Метрика недоступна: ${metric.title}`,
      description: metric.note ?? 'Данные не синхронизированы.',
      link: '/settings',
      queryParams: { section: 'workspace' },
    });
  }

  return changes;
}

function toneFor(definition: KpiDefinition, deltaPercent: number | null): InsightTone {
  if (deltaPercent === null || deltaPercent === 0) {
    return 'neutral';
  }
  const positive = definition.inverse ? deltaPercent < 0 : deltaPercent > 0;
  return positive ? 'positive' : 'negative';
}

function buildSparkline(series: DailyMetrics[], key: KpiKey): (number | null)[] {
  if (series.length === 0) {
    return [];
  }
  if (key === 'averageCheck') {
    return series.map((point) => (point.orders > 0 ? point.gmvOrdered / point.orders : null));
  }
  return series.map((point) => {
    switch (key) {
      case 'gmvOrdered':
        return point.gmvOrdered;
      case 'gmvBought':
        return point.gmvBought;
      case 'grossProfit':
        return point.grossProfit;
      case 'orders':
        return point.orders;
      case 'cogs':
        return point.cogs;
      default:
        return null;
    }
  });
}
