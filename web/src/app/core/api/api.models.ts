export type MarketplaceValue = 'wb' | 'ozon';
export type SyncRunType = 'full' | 'orders_stocks';
export type ReportStatus = 'queued' | 'running' | 'succeeded' | 'failed' | 'expired';

export interface ProblemDetails {
  title?: string;
  status?: number;
  detail?: string;
}

export interface UserResponse {
  id: string;
  username: string;
  telegramUserId: number | null;
}

export interface AuthTokenResponse {
  accessToken: string;
  expiresAt: string;
  user: UserResponse;
}

export interface PnlMetrics {
  gmvOrdered: number;
  gmvBought: number;
  orders: number;
  buyouts: number;
  cancellations: number;
  returns: number;
  unitsOrdered: number;
  unitsBought: number;
  averageCheck: number;
  cogs: number;
  grossProfit: number;
  grossMarginPercent: number | null;
  unitsWithoutCost: number;
  cogsComplete: boolean;
}

export interface MarketplaceMetrics {
  marketplace: string;
  metrics: PnlMetrics;
}

export interface DailyMetrics {
  date: string;
  gmvOrdered: number;
  gmvBought: number;
  orders: number;
  buyouts: number;
  cancellations: number;
  returns: number;
  unitsOrdered: number;
  unitsBought: number;
  cogs: number;
  grossProfit: number;
  grossMarginPercent: number | null;
  unitsWithoutCost: number;
}

export interface SkuMetrics {
  productId: string;
  marketplace: string;
  vendorCode: string | null;
  title: string | null;
  category: string | null;
  metrics: PnlMetrics;
}

export interface CategoryMetrics {
  category: string;
  metrics: PnlMetrics;
}

export interface UnavailableMetric {
  code: string;
  title: string;
  note: string | null;
}

export interface SummaryResponse {
  from: string;
  to: string;
  previousFrom: string;
  previousTo: string;
  marketplace: string | null;
  current: PnlMetrics;
  previous: PnlMetrics;
  byMarketplace: MarketplaceMetrics[];
  series: DailyMetrics[];
  bySku: SkuMetrics[];
  byCategory: CategoryMetrics[];
  notAvailable: UnavailableMetric[];
}

export interface SummaryQuery {
  from: string;
  to: string;
  marketplace?: MarketplaceValue;
}

export interface CreateReportRequest {
  type?: string | null;
  marketplace?: MarketplaceValue | null;
  dateFrom?: string | null;
  dateTo?: string | null;
}

export interface ReportJobResponse {
  id: string;
  type: string;
  marketplace: string | null;
  periodFrom: string;
  periodTo: string;
  status: ReportStatus;
  fileName: string | null;
  sizeBytes: number | null;
  downloadUrl: string | null;
  error: string | null;
  requestedBy: string | null;
  createdAt: string;
  startedAt: string | null;
  completedAt: string | null;
  expiresAt: string | null;
  deliveredAt: string | null;
  deliveryError: string | null;
}

export interface WbTokenStatus {
  configured: boolean;
  isActive: boolean;
  updatedAt: string | null;
}

export interface OzonCredentialsStatus {
  configured: boolean;
  isActive: boolean;
  hasPerformanceKey: boolean;
  updatedAt: string | null;
}

export interface OzonCredentialsRequest {
  clientId: string;
  apiKey: string;
  performanceApiKey: string | null;
}

export interface SyncCounts {
  products: number;
  prices: number;
  stocks: number;
  orders: number;
  sales: number;
}

export interface SyncRun {
  id: string;
  type: SyncRunType;
  trigger: 'manual' | 'scheduled';
  status: 'running' | 'succeeded' | 'failed';
  startedAt: string;
  finishedAt: string | null;
  durationMs: number | null;
  error: string | null;
  counts: SyncCounts;
}

export interface SyncAccount {
  id: string;
  marketplace: string;
  isActive: boolean;
  hasCredentials: boolean;
}

export interface SyncFreshness {
  productsUpdatedAt: string | null;
  pricesCapturedAt: string | null;
  stocksCapturedAt: string | null;
  ordersSyncedAt: string | null;
  salesSyncedAt: string | null;
}

export interface SyncStatusResponse {
  account: SyncAccount | null;
  activeRun: SyncRun | null;
  latestRun: SyncRun | null;
  lastSuccessfulFull: SyncRun | null;
  lastSuccessfulOrdersStocks: SyncRun | null;
  recentRuns: SyncRun[];
  freshness: SyncFreshness;
}

export interface SyncStartResponse {
  runId: string;
  type: SyncRunType;
  status: string;
  startedAt: string;
}
