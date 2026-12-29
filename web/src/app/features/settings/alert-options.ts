import type { AlertType } from '../../core/api/api.models';

export interface AlertTypeMeta {
  value: AlertType;
  label: string;
  thresholdLabel: string;
  unit: string;
  defaultThreshold: number;
  windowDays: number;
  cooldownMinutes: number;
  hint: string;
}

export const ALERT_TYPE_OPTIONS: readonly AlertTypeMeta[] = [
  {
    value: 'oos',
    label: 'OOS (нет в наличии)',
    thresholdLabel: 'OOS-дней ≥',
    unit: 'дн.',
    defaultThreshold: 1,
    windowDays: 7,
    cooldownMinutes: 60,
    hint: 'Суммарные дни без остатка по SKU за окно',
  },
  {
    value: 'sales_drop',
    label: 'Падение продаж',
    thresholdLabel: 'Падение выкупленных единиц ≥',
    unit: '%',
    defaultThreshold: 20,
    windowDays: 7,
    cooldownMinutes: 720,
    hint: 'Снижение выкупленных единиц к предыдущему равному периоду',
  },
  {
    value: 'revenue_drop',
    label: 'Падение выручки',
    thresholdLabel: 'Падение GMV выкупленного ≥',
    unit: '%',
    defaultThreshold: 20,
    windowDays: 7,
    cooldownMinutes: 720,
    hint: 'Снижение GMV выкупленного к предыдущему равному периоду',
  },
  {
    value: 'drr_high',
    label: 'Высокий ДРР',
    thresholdLabel: 'ДРР ≥',
    unit: '%',
    defaultThreshold: 25,
    windowDays: 7,
    cooldownMinutes: 720,
    hint: 'Доля рекламных расходов в GMV выкупленном',
  },
  {
    value: 'rating_low',
    label: 'Низкий рейтинг',
    thresholdLabel: 'Средний рейтинг ≤',
    unit: '★',
    defaultThreshold: 3.5,
    windowDays: 7,
    cooldownMinutes: 720,
    hint: 'Средняя оценка отзывов за период',
  },
  {
    value: 'returns_growth',
    label: 'Рост возвратов',
    thresholdLabel: 'Рост возвратов ≥',
    unit: '%',
    defaultThreshold: 50,
    windowDays: 7,
    cooldownMinutes: 720,
    hint: 'Рост количества возвратов к предыдущему периоду',
  },
  {
    value: 'fine',
    label: 'Штрафы и удержания',
    thresholdLabel: 'Штрафы и удержания ≥',
    unit: '₽',
    defaultThreshold: 1000,
    windowDays: 7,
    cooldownMinutes: 720,
    hint: 'Сумма штрафов и удержаний из финансовых операций',
  },
  {
    value: 'sync_failure',
    label: 'Ошибка синхронизации',
    thresholdLabel: 'Неуспешных синхронизаций ≥',
    unit: 'шт.',
    defaultThreshold: 1,
    windowDays: 1,
    cooldownMinutes: 60,
    hint: 'Количество неуспешных запусков синхронизации за окно',
  },
  {
    value: 'price_low',
    label: 'Цена ниже порога',
    thresholdLabel: 'Итоговая цена SKU <',
    unit: '₽',
    defaultThreshold: 500,
    windowDays: 1,
    cooldownMinutes: 720,
    hint: 'SKU с собственной итоговой ценой ниже порога',
  },
];

export function alertTypeMeta(type: string): AlertTypeMeta {
  return ALERT_TYPE_OPTIONS.find((option) => option.value === type) ?? ALERT_TYPE_OPTIONS[0]!;
}

export function formatAlertThreshold(value: number): string {
  return Number.isInteger(value)
    ? String(value)
    : value.toFixed(2).replace(/0+$/, '').replace(/\.$/, '').replace('.', ',');
}
