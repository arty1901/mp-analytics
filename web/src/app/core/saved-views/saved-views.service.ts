import { Injectable, computed, inject, signal } from '@angular/core';
import { addDays, MAX_PERIOD_DAYS, moscowToday } from '../../shared/format/period';
import { TokenStore } from '../auth/token-store';

export type SavedViewSection = 'overview' | 'analytics' | 'explorer';
export type SavedViewPeriodMode = 'relative' | 'fixed';

export interface SavedView {
  id: string;
  name: string;
  description?: string;
  section: SavedViewSection;
  route: string;
  queryParams: Record<string, string>;
  dataset?: string;
  metricIds?: string[];
  groupBy?: string;
  chartType?: string;
  periodMode: SavedViewPeriodMode;
  favorites: boolean;
  ownerId: string;
  createdAt: string;
  updatedAt: string;
}

export type SavedViewInput = Omit<SavedView, 'id' | 'createdAt' | 'updatedAt' | 'ownerId'>;

export const SAVED_VIEWS_STORAGE_PREFIX = 'mp-analytics.saved-views.v1';
const MAX_SAVED_VIEWS = 100;
const SECTIONS: readonly SavedViewSection[] = ['overview', 'analytics', 'explorer'];
let idCounter = 0;

export function savedViewsStorageKey(ownerId: string): string {
  return `${SAVED_VIEWS_STORAGE_PREFIX}.${ownerId}`;
}

@Injectable({ providedIn: 'root' })
export class SavedViewsService {
  private readonly tokens = inject(TokenStore);
  private readonly viewsSignal = signal<SavedView[]>([]);
  private loadedOwner = '';
  private workspaceId: string | null = null;

  readonly views = this.viewsSignal.asReadonly();
  readonly favorites = computed(() => this.viewsSignal().filter((view) => view.favorites));

  constructor() {
    this.reloadForOwner();
  }

  useWorkspace(workspaceId: string | null): void {
    this.workspaceId = workspaceId;
    this.reloadForOwner();
  }

  reloadForOwner(): void {
    const ownerKey = this.storageOwnerKey();
    this.loadedOwner = ownerKey;
    this.viewsSignal.set(loadViews(ownerKey));
  }

  create(input: SavedViewInput): SavedView {
    this.ensureOwner();
    const now = new Date().toISOString();
    const view: SavedView = {
      ...input,
      id: nextViewId(),
      name: normalizeName(input.name),
      queryParams: { ...input.queryParams },
      description: input.description?.trim() || undefined,
      ownerId: this.currentOwnerId(),
      createdAt: now,
      updatedAt: now,
    };
    this.viewsSignal.update((views) => [view, ...views].slice(0, MAX_SAVED_VIEWS));
    this.persist();
    return view;
  }

  update(id: string, patch: Partial<SavedView>): void {
    this.ensureOwner();
    let updated = false;
    this.viewsSignal.update((views) =>
      views.map((view) => {
        if (view.id !== id) {
          return view;
        }
        updated = true;
        return {
          ...view,
          ...patch,
          id: view.id,
          ownerId: view.ownerId,
          createdAt: view.createdAt,
          name: patch.name !== undefined ? normalizeName(patch.name) : view.name,
          queryParams: patch.queryParams ? { ...patch.queryParams } : view.queryParams,
          updatedAt: new Date().toISOString(),
        };
      }),
    );
    if (updated) {
      this.persist();
    }
  }

  duplicate(id: string): SavedView | null {
    this.ensureOwner();
    const source = this.viewsSignal().find((view) => view.id === id);
    if (!source) {
      return null;
    }

    const name = uniqueCopyName(
      source.name,
      this.viewsSignal().map((view) => view.name),
    );
    return this.create({
      ...source,
      name,
      favorites: false,
    });
  }

  remove(id: string): void {
    this.ensureOwner();
    const next = this.viewsSignal().filter((view) => view.id !== id);
    if (next.length === this.viewsSignal().length) {
      return;
    }
    this.viewsSignal.set(next);
    this.persist();
  }

  toggleFavorite(id: string): void {
    this.ensureOwner();
    const view = this.viewsSignal().find((item) => item.id === id);
    if (!view) {
      return;
    }
    this.update(id, { favorites: !view.favorites });
  }

  resolveQueryParams(view: SavedView, today: string = moscowToday()): Record<string, string> {
    const params = { ...view.queryParams };
    if (view.periodMode !== 'relative') {
      return params;
    }
    const days = relativePeriodDays(params);
    if (days === null) {
      return params;
    }
    params['from'] = addDays(today, -(days - 1));
    params['to'] = today;
    return params;
  }

  private ensureOwner(): void {
    const ownerKey = this.storageOwnerKey();
    if (ownerKey !== this.loadedOwner) {
      this.reloadForOwner();
    }
  }

  private currentOwnerId(): string {
    return this.tokens.user()?.id ?? 'local';
  }

  private storageOwnerKey(): string {
    const ownerId = this.currentOwnerId();
    return this.workspaceId ? `${ownerId}:${this.workspaceId}` : ownerId;
  }

  private persist(): void {
    try {
      localStorage.setItem(
        savedViewsStorageKey(this.storageOwnerKey()),
        JSON.stringify(this.viewsSignal()),
      );
    } catch {
      // Storage may be unavailable; in-memory views remain active.
    }
  }
}

function loadViews(ownerId: string): SavedView[] {
  try {
    const raw = localStorage.getItem(savedViewsStorageKey(ownerId));
    if (!raw) {
      return [];
    }
    const parsed: unknown = JSON.parse(raw);
    if (!Array.isArray(parsed)) {
      return [];
    }
    const views: SavedView[] = [];
    for (const item of parsed) {
      const view = parseView(item, ownerId);
      if (view) {
        views.push(view);
      }
      if (views.length >= MAX_SAVED_VIEWS) {
        break;
      }
    }
    return views;
  } catch {
    return [];
  }
}

function parseView(value: unknown, ownerId: string): SavedView | null {
  if (!value || typeof value !== 'object') {
    return null;
  }
  const data = value as Record<string, unknown>;
  if (
    typeof data['id'] !== 'string' ||
    !data['id'].trim() ||
    typeof data['name'] !== 'string' ||
    !data['name'].trim() ||
    !isSection(data['section']) ||
    typeof data['route'] !== 'string' ||
    !data['route'].trim()
  ) {
    return null;
  }

  const now = new Date().toISOString();
  const createdAt = typeof data['createdAt'] === 'string' ? data['createdAt'] : now;
  const updatedAt = typeof data['updatedAt'] === 'string' ? data['updatedAt'] : createdAt;
  const periodMode: SavedViewPeriodMode = data['periodMode'] === 'fixed' ? 'fixed' : 'relative';
  const queryParams = parseQueryParams(data['queryParams']);
  const metricIds = Array.isArray(data['metricIds'])
    ? data['metricIds'].filter((item): item is string => typeof item === 'string')
    : undefined;
  return {
    id: data['id'],
    name: data['name'].trim(),
    description: typeof data['description'] === 'string' ? data['description'] : undefined,
    section: data['section'],
    route: data['route'],
    queryParams,
    dataset: typeof data['dataset'] === 'string' ? data['dataset'] : undefined,
    metricIds,
    groupBy: typeof data['groupBy'] === 'string' ? data['groupBy'] : undefined,
    chartType: typeof data['chartType'] === 'string' ? data['chartType'] : undefined,
    periodMode,
    favorites: data['favorites'] === true,
    ownerId,
    createdAt,
    updatedAt,
  };
}

function parseQueryParams(value: unknown): Record<string, string> {
  if (!value || typeof value !== 'object' || Array.isArray(value)) {
    return {};
  }
  const result: Record<string, string> = {};
  for (const [key, entry] of Object.entries(value)) {
    if (typeof entry === 'string' || typeof entry === 'number' || typeof entry === 'boolean') {
      result[key] = String(entry);
    }
  }
  return result;
}

function isSection(value: unknown): value is SavedViewSection {
  return typeof value === 'string' && SECTIONS.includes(value as SavedViewSection);
}

const ISO_DATE_PATTERN = /^\d{4}-\d{2}-\d{2}$/;

function relativePeriodDays(params: Record<string, string>): number | null {
  const from = params['from'];
  const to = params['to'];
  if (!from || !to || !ISO_DATE_PATTERN.test(from) || !ISO_DATE_PATTERN.test(to)) {
    return null;
  }
  const fromMs = Date.parse(`${from}T00:00:00.000Z`);
  const toMs = Date.parse(`${to}T00:00:00.000Z`);
  if (
    !Number.isFinite(fromMs) ||
    !Number.isFinite(toMs) ||
    new Date(fromMs).toISOString().slice(0, 10) !== from ||
    new Date(toMs).toISOString().slice(0, 10) !== to ||
    toMs < fromMs
  ) {
    return null;
  }
  const days = Math.round((toMs - fromMs) / 86_400_000) + 1;
  return days >= 1 && days <= MAX_PERIOD_DAYS ? days : null;
}

function normalizeName(name: string): string {
  return name.trim() || 'Без названия';
}

function nextViewId(): string {
  idCounter += 1;
  return `view-${Date.now()}-${idCounter}`;
}

function uniqueCopyName(baseName: string, existing: string[]): string {
  const base = baseName.replace(/\s*\(копия(?: \d+)?\)$/u, '');
  let candidate = `${base} (копия)`;
  let index = 2;
  while (existing.includes(candidate)) {
    candidate = `${base} (копия ${index})`;
    index += 1;
  }
  return candidate;
}
