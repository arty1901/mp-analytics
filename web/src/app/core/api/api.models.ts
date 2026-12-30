export type MarketplaceValue = 'wb' | 'ozon';

export interface MetricDefinition {
  code: string;
  title: string;
  formula: string;
  source: string;
  granularity: string;
  available: boolean;
  note: string | null;
}
export type SyncRunType = 'full' | 'orders_stocks' | 'selected';
export type ReportStatus = 'queued' | 'running' | 'succeeded' | 'failed' | 'expired';
export type ReportType =
  | 'summary'
  | 'assortment'
  | 'stocks'
  | 'ads'
  | 'funnel'
  | 'reviews'
  | 'search'
  | 'finance'
  | 'supplies'
  | 'prices';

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

export type WorkspaceRole = 'viewer' | 'editor' | 'admin' | 'owner';

export interface WorkspaceMembership {
  workspaceId: string;
  name: string;
  role: WorkspaceRole;
}

export interface MeResponse {
  id: string;
  username: string;
  telegramUserId: number | null;
  workspaces: WorkspaceMembership[];
}

export interface WorkspaceResponse {
  id: string;
  name: string;
  role: WorkspaceRole;
  createdAt: string;
  updatedAt: string;
}

export interface WorkspaceMember {
  userId: string;
  username: string;
  role: WorkspaceRole;
  isActive: boolean;
  joinedAt: string;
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
  category?: string | null;
  sku?: string | null;
  warehouse?: string | null;
  campaign?: string | null;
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
  category: string | null;
  sku: string | null;
  warehouse: string | null;
  campaign: string | null;
}

export interface AbcCounts {
  a: number;
  b: number;
  c: number;
}

export interface XyzCounts {
  x: number;
  y: number;
  z: number;
}

export interface AssortmentSku {
  productId: string;
  marketplace: string;
  vendorCode: string | null;
  title: string | null;
  category: string | null;
  gmvBought: number;
  cogs: number;
  grossProfit: number;
  grossMarginPercent: number | null;
  gmvSharePercent: number | null;
  grossProfitSharePercent: number | null;
  unitsBought: number;
  unitsWithoutCost: number;
  cogsComplete: boolean;
  abcRevenue: string;
  abcProfit: string;
  xyz: string;
  coefficientOfVariationPercent: number | null;
  latestStock: number;
  deadStock: boolean;
  isNew: boolean;
}

export interface AssortmentDailyPoint {
  date: string;
  gmvBought: number;
  grossProfit: number;
  unitsBought: number;
}

export interface AssortmentResponse {
  from: string;
  to: string;
  marketplace: string | null;
  category: string | null;
  sku: string | null;
  abcThresholdA: number;
  abcThresholdB: number;
  xyzThresholdX: number;
  xyzThresholdY: number;
  productCount: number;
  gmvBought: number;
  cogs: number;
  grossProfit: number;
  grossMarginPercent: number | null;
  unitsWithoutCost: number;
  cogsComplete: boolean;
  abcRevenueCounts: AbcCounts;
  abcProfitCounts: AbcCounts;
  xyzCounts: XyzCounts;
  deadStockCount: number;
  newCount: number;
  categories: string[];
  series: AssortmentDailyPoint[];
  bySku: AssortmentSku[];
}

export interface AssortmentQuery {
  from: string;
  to: string;
  marketplace?: MarketplaceValue;
  category?: string;
  sku?: string;
}

export interface StockWarehouseBreakdown {
  warehouse: string;
  quantity: number;
  oosDays: number;
  observedDays: number;
}

export interface StockSku {
  productId: string;
  marketplace: string;
  vendorCode: string | null;
  title: string | null;
  category: string | null;
  stockKnown: boolean;
  currentStock: number;
  daysOfCover: number | null;
  turnoverDays: number | null;
  avgDailySales: number;
  oosDays: number;
  observedDays: number;
  lostSalesUnits: number;
  lostSalesEstimate: number;
  gmvBought: number;
  cogs: number;
  stockValue: number;
  stockUnitsWithoutCost: number;
  cogsComplete: boolean;
  warehouses: StockWarehouseBreakdown[];
}

export interface StockDailyPoint {
  date: string;
  observed: boolean;
  stockUnits: number | null;
  oosSkuCount: number | null;
}

export interface StockWarehouseSummary {
  warehouse: string;
  stockUnits: number;
  skuCount: number;
  zeroStockSkuCount: number;
  oosDays: number;
  observedDays: number;
}

export interface StocksResponse {
  from: string;
  to: string;
  marketplace: string | null;
  category: string | null;
  sku: string | null;
  warehouse: string | null;
  totalStockUnits: number;
  totalStockValue: number;
  stockUnitsWithoutCost: number;
  skuCount: number;
  zeroStockSkuCount: number;
  totalOosDays: number;
  lostSalesUnits: number;
  lostSalesEstimate: number;
  observedDays: number;
  latestCapturedAt: string | null;
  categories: string[];
  warehouses: string[];
  series: StockDailyPoint[];
  byWarehouse: StockWarehouseSummary[];
  bySku: StockSku[];
}

export interface StocksQuery {
  from: string;
  to: string;
  marketplace?: MarketplaceValue;
  category?: string;
  sku?: string;
  warehouse?: string;
}

export interface AdsTotals {
  impressions: number;
  clicks: number;
  spend: number;
  attributedRevenue: number;
  orders: number;
  ctrPercent: number | null;
  cpc: number | null;
  drrPercent: number | null;
  roas: number | null;
}

export interface AdDailyPoint {
  date: string;
  spend: number;
  attributedRevenue: number;
  clicks: number;
  impressions: number;
  orders: number;
}

export interface AdCampaignOption {
  marketplace: string;
  campaignId: string;
  campaignName: string | null;
}

export interface AdCampaign {
  marketplace: string;
  campaignId: string;
  campaignName: string | null;
  skuCount: number;
  impressions: number;
  clicks: number;
  spend: number;
  attributedRevenue: number;
  orders: number;
  ctrPercent: number | null;
  cpc: number | null;
  drrPercent: number | null;
  roas: number | null;
}

export interface AdSku {
  productId: string;
  marketplace: string;
  vendorCode: string | null;
  title: string | null;
  impressions: number;
  clicks: number;
  spend: number;
  attributedRevenue: number;
  orders: number;
  ctrPercent: number | null;
  cpc: number | null;
  drrPercent: number | null;
  roas: number | null;
}

export interface AdsResponse {
  from: string;
  to: string;
  previousFrom: string;
  previousTo: string;
  marketplace: string | null;
  category: string | null;
  sku: string | null;
  campaign: string | null;
  current: AdsTotals;
  previous: AdsTotals;
  gmvBought: number;
  previousGmvBought: number;
  categories: string[];
  campaigns: AdCampaignOption[];
  series: AdDailyPoint[];
  byCampaign: AdCampaign[];
  bySku: AdSku[];
}

export interface AdsQuery {
  from: string;
  to: string;
  marketplace?: MarketplaceValue;
  category?: string;
  sku?: string;
  campaign?: string;
}

export interface FunnelTotals {
  views: number;
  addToCart: number;
  orders: number;
  buyouts: number;
  viewToCartPercent: number | null;
  cartToOrderPercent: number | null;
  orderToBuyoutPercent: number | null;
  overallConversionPercent: number | null;
}

export interface FunnelDailyPoint {
  date: string;
  views: number;
  addToCart: number;
  orders: number;
  buyouts: number;
}

export interface FunnelSku {
  productId: string | null;
  marketplace: string;
  productExternalId: string;
  vendorCode: string | null;
  title: string | null;
  category: string | null;
  metrics: FunnelTotals;
}

export interface FunnelResponse {
  from: string;
  to: string;
  previousFrom: string;
  previousTo: string;
  marketplace: string | null;
  category: string | null;
  sku: string | null;
  current: FunnelTotals;
  previous: FunnelTotals;
  categories: string[];
  series: FunnelDailyPoint[];
  bySku: FunnelSku[];
}

export interface FunnelQuery {
  from: string;
  to: string;
  marketplace?: MarketplaceValue;
  category?: string;
  sku?: string;
}

export interface RatingDistribution {
  five: number;
  four: number;
  three: number;
  two: number;
  one: number;
}

export interface ReviewsTotals {
  reviewCount: number;
  averageRating: number | null;
  positiveCount: number;
  negativeCount: number;
  neutralCount: number;
  positivePercent: number | null;
  negativePercent: number | null;
  responseRatePercent: number | null;
  averageResponseHours: number | null;
  questionCount: number;
  answeredQuestionCount: number;
  questionAnswerRatePercent: number | null;
}

export interface ReviewTheme {
  theme: string;
  label: string;
  kind: string;
  count: number;
  sharePercent: number | null;
}

export interface ReviewDailyPoint {
  date: string;
  reviewCount: number;
  averageRating: number | null;
  negativeCount: number;
  questionCount: number;
}

export interface ReviewSample {
  marketplace: string;
  vendorCode: string | null;
  productTitle: string | null;
  rating: number;
  snippet: string;
  createdAt: string;
  responded: boolean;
}

export interface ReviewsSku {
  productId: string | null;
  marketplace: string;
  vendorCode: string | null;
  title: string | null;
  category: string | null;
  reviewCount: number;
  averageRating: number | null;
  positiveCount: number;
  negativeCount: number;
  responseRatePercent: number | null;
  questionCount: number;
  answeredQuestionCount: number;
}

export interface ReviewsResponse {
  from: string;
  to: string;
  previousFrom: string;
  previousTo: string;
  marketplace: string | null;
  category: string | null;
  sku: string | null;
  current: ReviewsTotals;
  previous: ReviewsTotals;
  distribution: RatingDistribution;
  categories: string[];
  themes: ReviewTheme[];
  series: ReviewDailyPoint[];
  recentSamples: ReviewSample[];
  bySku: ReviewsSku[];
}

export interface ReviewsQuery {
  from: string;
  to: string;
  marketplace?: MarketplaceValue;
  category?: string;
  sku?: string;
}

export interface SearchTotals {
  uniqueQueries: number;
  impressions: number;
  clicks: number;
  orders: number;
  revenue: number;
  ctrPercent: number | null;
  clickToOrderPercent: number | null;
  orderSharePercent: number | null;
  averagePosition: number | null;
}

export interface SearchQueryRow {
  queryText: string;
  impressions: number;
  clicks: number;
  orders: number;
  revenue: number;
  ctrPercent: number | null;
  clickToOrderPercent: number | null;
  averagePosition: number | null;
}

export interface SearchDailyPoint {
  date: string;
  impressions: number;
  clicks: number;
  orders: number;
  revenue: number;
}

export interface SearchSku {
  productId: string | null;
  marketplace: string;
  vendorCode: string | null;
  title: string | null;
  category: string | null;
  metrics: SearchTotals;
}

export interface SearchResponse {
  from: string;
  to: string;
  previousFrom: string;
  previousTo: string;
  marketplace: string | null;
  category: string | null;
  sku: string | null;
  current: SearchTotals;
  previous: SearchTotals;
  categories: string[];
  series: SearchDailyPoint[];
  topQueries: SearchQueryRow[];
  bySku: SearchSku[];
}

export interface SearchQuery {
  from: string;
  to: string;
  marketplace?: MarketplaceValue;
  category?: string;
  sku?: string;
}

export interface FinanceTotals {
  revenue: number;
  commission: number;
  logistics: number;
  storage: number;
  acquiring: number;
  penalties: number;
  deductions: number;
  otherDeductions: number;
  totalDeductions: number;
  netRevenue: number;
  payouts: number;
  cogs: number;
  ads: number;
  contributionMargin: number;
  contributionMarginPercent: number | null;
  gmvOrdered: number;
  gmvBought: number;
  ordersCount: number;
  buyouts: number;
  unitsBought: number;
  unitsWithoutCost: number;
  operationsCount: number;
}

export interface Reconciliation {
  ordersCount: number;
  ordersGmv: number;
  buyouts: number;
  salesGmv: number;
  financeRevenue: number;
  financeSalesOperationsCount: number;
  financeOrdersCount: number | null;
  difference: number;
  differencePercent: number | null;
  status: 'matched' | 'mismatch' | 'unavailable' | string;
}

export interface FinanceDailyPoint {
  date: string;
  revenue: number;
  totalDeductions: number;
  netRevenue: number;
  cogs: number;
  ads: number;
  contributionMargin: number;
  operationsCount: number;
}

export interface FinanceOperationType {
  operationType: string;
  label: string;
  count: number;
  amount: number;
}

export interface FinanceOperation {
  operationDate: string;
  marketplace: string;
  operationType: string;
  operationTypeLabel: string;
  orderNumber: string | null;
  vendorCode: string | null;
  amount: number;
}

export interface FinanceSku {
  productId: string | null;
  marketplace: string;
  vendorCode: string | null;
  productExternalId: string | null;
  title: string | null;
  category: string | null;
  revenue: number;
  salesRevenue: number;
  commission: number;
  logistics: number;
  storage: number;
  acquiring: number;
  penalties: number;
  deductions: number;
  otherDeductions: number;
  totalDeductions: number;
  netRevenue: number;
  cogs: number;
  ads: number;
  contributionMargin: number;
  contributionMarginPercent: number | null;
  unitsBought: number;
  unitsWithoutCost: number;
  contributionPerUnit: number | null;
}

export interface FinanceResponse {
  from: string;
  to: string;
  previousFrom: string;
  previousTo: string;
  marketplace: string | null;
  category: string | null;
  sku: string | null;
  current: FinanceTotals;
  previous: FinanceTotals;
  reconciliation: Reconciliation;
  previousReconciliation: Reconciliation;
  categories: string[];
  series: FinanceDailyPoint[];
  byOperationType: FinanceOperationType[];
  bySku: FinanceSku[];
  operations: FinanceOperation[];
}

export interface FinanceQuery {
  from: string;
  to: string;
  marketplace?: MarketplaceValue;
  category?: string;
  sku?: string;
}

export interface SupplyTotals {
  supplyCount: number;
  plannedUnits: number;
  acceptedUnits: number;
  rejectedUnits: number;
  discrepancyUnits: number;
  acceptedSupplyCount: number;
  onTimeSupplyCount: number;
  acceptanceRatePercent: number | null;
  onTimePercent: number | null;
  averageAcceptanceDays: number | null;
}

export interface SupplyDailyPoint {
  date: string;
  supplyCount: number;
  plannedUnits: number;
  acceptedUnits: number;
  rejectedUnits: number;
}

export interface SupplyStatus {
  status: string;
  label: string;
  count: number;
  plannedUnits: number;
  acceptedUnits: number;
  rejectedUnits: number;
}

export interface SupplyWarehouse {
  warehouse: string;
  supplyCount: number;
  plannedUnits: number;
  acceptedUnits: number;
  rejectedUnits: number;
  acceptanceRatePercent: number | null;
}

export interface SupplyRow {
  marketplace: string;
  number: string;
  status: string;
  statusLabel: string;
  warehouse: string | null;
  plannedAt: string;
  shippedAt: string | null;
  acceptedAt: string | null;
  plannedUnits: number;
  acceptedUnits: number;
  rejectedUnits: number;
  discrepancyUnits: number;
  onTime: boolean | null;
}

export interface SuppliesResponse {
  from: string;
  to: string;
  previousFrom: string;
  previousTo: string;
  marketplace: string | null;
  warehouse: string | null;
  current: SupplyTotals;
  previous: SupplyTotals;
  warehouses: string[];
  series: SupplyDailyPoint[];
  byStatus: SupplyStatus[];
  byWarehouse: SupplyWarehouse[];
  supplies: SupplyRow[];
}

export interface SuppliesQuery {
  from: string;
  to: string;
  marketplace?: MarketplaceValue;
  warehouse?: string;
}

export interface PricesTotals {
  productsCount: number;
  productsWithCompetitorData: number;
  productsWithOwnPrice: number;
  averageOwnPrice: number | null;
  averageDiscountPercent: number | null;
  averageCompetitorPrice: number | null;
  averagePriceIndexPercent: number | null;
  cheaperCount: number;
  equalCount: number;
  moreExpensiveCount: number;
}

export interface PriceDailyPoint {
  date: string;
  averageOwnPrice: number | null;
  averageCompetitorPrice: number | null;
  productsCount: number;
}

export interface ProductPrice {
  productId: string | null;
  marketplace: string;
  vendorCode: string | null;
  productExternalId: string | null;
  title: string | null;
  category: string | null;
  ownPrice: number | null;
  priceBeforeDiscount: number | null;
  discountPercent: number | null;
  competitorMinPrice: number | null;
  competitorAveragePrice: number | null;
  competitorMaxPrice: number | null;
  cheapestCompetitorName: string | null;
  priceIndexPercent: number | null;
  status: 'cheaper' | 'equal' | 'more_expensive' | 'no_data' | string;
  competitorCount: number;
}

export interface PricesResponse {
  from: string;
  to: string;
  marketplace: string | null;
  category: string | null;
  sku: string | null;
  totals: PricesTotals;
  competitorDataAvailable: boolean;
  categories: string[];
  competitors: string[];
  series: PriceDailyPoint[];
  products: ProductPrice[];
}

export interface PricesQuery {
  from: string;
  to: string;
  marketplace?: MarketplaceValue;
  category?: string;
  sku?: string;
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
  ads: number;
  funnel: number;
  reviews: number;
  questions: number;
  searchQueries: number;
  financeOperations: number;
  supplies: number;
  competitorPrices: number;
}

export interface SyncIssue {
  blockKey: string;
  blockTitle: string;
  severity: string;
  message: string;
}

export interface SyncRequirement {
  kind: string;
  title: string;
  description: string;
}

export interface SyncRestriction {
  kind: string;
  title: string;
  description: string;
}

export interface SyncBlock {
  key: string;
  section: string;
  title: string;
  available: boolean;
  unavailableReason: string | null;
  requirements: SyncRequirement[];
  restrictions: SyncRestriction[];
  freshnessAt: string | null;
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
  blocks?: string[] | null;
  issues?: SyncIssue[] | null;
}

export interface SyncAccount {
  id: string;
  marketplace: string;
  isActive: boolean;
  hasCredentials: boolean;
  hasPerformanceKey?: boolean;
}

export interface SyncFreshness {
  productsUpdatedAt: string | null;
  pricesCapturedAt: string | null;
  stocksCapturedAt: string | null;
  ordersSyncedAt: string | null;
  salesSyncedAt: string | null;
  adsSyncedAt: string | null;
  funnelSyncedAt: string | null;
  reviewsSyncedAt: string | null;
  questionsSyncedAt: string | null;
  searchQueriesSyncedAt: string | null;
  financeSyncedAt: string | null;
  suppliesSyncedAt: string | null;
  competitorPricesSyncedAt: string | null;
}

export interface SyncStatusResponse {
  account: SyncAccount | null;
  activeRun: SyncRun | null;
  latestRun: SyncRun | null;
  lastSuccessfulFull: SyncRun | null;
  lastSuccessfulOrdersStocks: SyncRun | null;
  recentRuns: SyncRun[];
  freshness: SyncFreshness;
  blocks?: SyncBlock[] | null;
}

export interface SyncStartResponse {
  runId: string;
  type: SyncRunType;
  status: string;
  startedAt: string;
  blocks?: string[] | null;
}

export type AiColumnFormat = 'text' | 'money' | 'count' | 'percent' | 'number' | 'date';

export interface AiTableColumn {
  key: string;
  label: string;
  format: AiColumnFormat;
}

export type AiTableRow = Record<string, string>;

export interface AiTable {
  title: string;
  columns: AiTableColumn[];
  rows: AiTableRow[];
}

export interface AiUsage {
  promptTokens: number;
  completionTokens: number;
  totalTokens: number;
  questionsToday: number;
  dailyLimit: number;
}

export interface AskAiRequest {
  question: string;
  context?: string;
  from?: string;
  to?: string;
  marketplace?: MarketplaceValue;
}

export interface AskAiResponse {
  answer: string;
  table: AiTable | null;
  tools: string[];
  usage: AiUsage;
  cached: boolean;
  fallback: boolean;
  from: string;
  to: string;
  marketplace: string | null;
  generatedAt: string;
}

export type AlertType =
  | 'oos'
  | 'sales_drop'
  | 'revenue_drop'
  | 'drr_high'
  | 'rating_low'
  | 'returns_growth'
  | 'fine'
  | 'sync_failure'
  | 'price_low';

export interface SaveAlertRuleRequest {
  type: AlertType;
  name: string | null;
  marketplace: MarketplaceValue | null;
  isEnabled: boolean;
  threshold: number;
  windowDays: number;
  cooldownMinutes: number;
  chatId: number | null;
}

export interface AlertRule {
  id: string;
  type: AlertType;
  typeLabel: string;
  name: string;
  marketplace: string | null;
  isEnabled: boolean;
  threshold: number;
  windowDays: number;
  cooldownMinutes: number;
  chatId: number | null;
  lastTriggeredAt: string | null;
  createdBy: string | null;
  createdAt: string;
  updatedAt: string;
}

export interface AlertEvent {
  id: string;
  ruleId: string | null;
  type: AlertType;
  typeLabel: string;
  severity: 'warning' | 'critical' | string;
  marketplace: string | null;
  title: string;
  message: string;
  triggerValue: number | null;
  thresholdValue: number | null;
  entityKey: string | null;
  triggeredAt: string;
  deliveredAt: string | null;
  deliveryError: string | null;
}

export interface AlertCheckResponse {
  rulesChecked: number;
  triggered: number;
  delivered: number;
  skipped: number;
  errors: number;
  checkedAt: string;
  events: AlertEvent[];
}

export interface CostHistory {
  id: string;
  sku: string;
  cost: number;
  packagingCost: number;
  otherCosts: number;
  totalUnitCost: number;
  effectiveFrom: string;
  note: string | null;
  createdBy: string | null;
  createdAt: string;
  updatedAt: string | null;
}

export interface CostSku {
  sku: string;
  current: CostHistory | null;
  history: CostHistory[];
}

export interface SetCostRequest {
  cost: number;
  packagingCost: number;
  otherCosts: number;
  effectiveFrom: string | null;
  note: string | null;
}

export interface CostImportError {
  rowNumber: number;
  sku: string | null;
  message: string;
}

export interface CostImport {
  id: string;
  fileName: string;
  format: string;
  importedBy: string | null;
  totalRows: number;
  createdCount: number;
  updatedCount: number;
  failedCount: number;
  errors: CostImportError[];
  createdAt: string;
}
