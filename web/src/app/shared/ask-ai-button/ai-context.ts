export const AI_CONTEXT_MAX_LENGTH = 64;

const FILTER_SEPARATOR = '; ';
const KEY_VALUE_SEPARATOR = '=';
const ELLIPSIS = '…';

export interface AiContextFilterValues {
  category?: string | null;
  sku?: string | null;
  warehouse?: string | null;
  campaign?: string | null;
}

export interface AiContextFilterPart {
  label: string;
  value: string;
}

interface FilterDefinition {
  key: keyof AiContextFilterValues;
  label: string;
}

const FILTER_DEFINITIONS: readonly FilterDefinition[] = [
  { key: 'category', label: 'кат' },
  { key: 'sku', label: 'SKU' },
  { key: 'warehouse', label: 'скл' },
  { key: 'campaign', label: 'камп' },
];

const FILTER_LABEL_ALIASES: Record<string, string> = {
  кат: 'категория',
  category: 'категория',
  sku: 'SKU',
  скл: 'склад',
  warehouse: 'склад',
  камп: 'кампания',
  campaign: 'кампания',
};

/**
 * Builds the AI context string accepted by the backend (`AskAiRequest.Context`, max 64 chars).
 * The screen context stays first so existing context labels keep working; active filters are
 * appended as compact `; key=value` pairs and truncated to fit the backend limit.
 */
export function buildAiContext(context: string, filters: AiContextFilterValues = {}): string {
  const base = sanitize(context).slice(0, AI_CONTEXT_MAX_LENGTH);
  if (!base) {
    return '';
  }

  let result = base;
  for (const definition of FILTER_DEFINITIONS) {
    const value = sanitize(filters[definition.key]);
    if (!value) {
      continue;
    }

    const prefix = `${FILTER_SEPARATOR}${definition.label}${KEY_VALUE_SEPARATOR}`;
    const remaining = AI_CONTEXT_MAX_LENGTH - result.length - prefix.length;
    if (remaining < 2) {
      continue;
    }

    const clipped =
      value.length <= remaining ? value : `${value.slice(0, remaining - 1).trimEnd()}${ELLIPSIS}`;
    if (clipped.replace(ELLIPSIS, '').length === 0) {
      continue;
    }

    result += `${prefix}${clipped}`;
  }

  return result;
}

export function splitAiContext(raw: string | null | undefined): {
  base: string | null;
  filters: AiContextFilterPart[];
} {
  const normalized = raw?.trim();
  if (!normalized) {
    return { base: null, filters: [] };
  }

  const [basePart = '', ...rest] = normalized.split(FILTER_SEPARATOR);
  const base = basePart.trim() || null;
  const filters: AiContextFilterPart[] = [];
  for (const part of rest) {
    const separator = keyValueSeparatorIndex(part);
    if (separator <= 0) {
      continue;
    }

    const rawLabel = part.slice(0, separator).trim();
    const value = part.slice(separator + 1).trim();
    if (rawLabel && value) {
      filters.push({ label: normalizeLabel(rawLabel), value });
    }
  }

  return { base, filters };
}

function keyValueSeparatorIndex(part: string): number {
  const equals = part.indexOf(KEY_VALUE_SEPARATOR);
  if (equals >= 0) {
    return equals;
  }

  return part.indexOf(':');
}

function normalizeLabel(label: string): string {
  return FILTER_LABEL_ALIASES[label.toLowerCase()] ?? label;
}

function sanitize(value: string | null | undefined): string {
  const normalized = sanitizeText(value ?? '').trim();
  return normalized.replace(/\s+/g, ' ');
}

function sanitizeText(value: string): string {
  let result = '';
  for (const char of value) {
    const code = char.charCodeAt(0);
    result += code < 0x20 || code === 0x7f ? ' ' : char;
  }
  return result;
}
