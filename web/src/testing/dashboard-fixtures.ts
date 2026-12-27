import type {
  FinanceResponse,
  FunnelResponse,
  PricesResponse,
  ReviewsResponse,
  SearchResponse,
  SuppliesResponse,
} from '../app/core/api/api.models';

export function createFunnelResponse(overrides: Partial<FunnelResponse> = {}): FunnelResponse {
  const totals = {
    views: 1000,
    addToCart: 200,
    orders: 50,
    buyouts: 40,
    viewToCartPercent: 20,
    cartToOrderPercent: 25,
    orderToBuyoutPercent: 80,
    overallConversionPercent: 4,
  };
  const previousTotals = {
    views: 800,
    addToCart: 160,
    orders: 40,
    buyouts: 30,
    viewToCartPercent: 20,
    cartToOrderPercent: 25,
    orderToBuyoutPercent: 75,
    overallConversionPercent: 3.75,
  };
  return {
    from: '2026-11-29',
    to: '2026-12-28',
    previousFrom: '2026-10-30',
    previousTo: '2026-11-28',
    marketplace: null,
    category: null,
    sku: null,
    current: totals,
    previous: previousTotals,
    categories: ['Футболки', 'Худи'],
    series: [{ date: '2026-12-27', views: 100, addToCart: 20, orders: 5, buyouts: 4 }],
    bySku: [
      {
        productId: 'p1',
        marketplace: 'wb',
        productExternalId: 'ext-1',
        vendorCode: 'TSH-BASIC-01',
        title: 'Футболка базовая',
        category: 'Футболки',
        metrics: totals,
      },
    ],
    ...overrides,
  };
}

export function createEmptyFunnelResponse(): FunnelResponse {
  const zero = {
    views: 0,
    addToCart: 0,
    orders: 0,
    buyouts: 0,
    viewToCartPercent: null,
    cartToOrderPercent: null,
    orderToBuyoutPercent: null,
    overallConversionPercent: null,
  };
  return createFunnelResponse({
    current: zero,
    previous: zero,
    categories: [],
    series: [],
    bySku: [],
  });
}

export function createReviewsResponse(overrides: Partial<ReviewsResponse> = {}): ReviewsResponse {
  const totals = {
    reviewCount: 40,
    averageRating: 4.25,
    positiveCount: 30,
    negativeCount: 6,
    neutralCount: 4,
    positivePercent: 75,
    negativePercent: 15,
    responseRatePercent: 50,
    averageResponseHours: 6.5,
    questionCount: 10,
    answeredQuestionCount: 8,
    questionAnswerRatePercent: 80,
  };
  const previousTotals = {
    ...totals,
    reviewCount: 30,
    averageRating: 4,
    negativeCount: 4,
  };
  return {
    from: '2026-11-29',
    to: '2026-12-28',
    previousFrom: '2026-10-30',
    previousTo: '2026-11-28',
    marketplace: null,
    category: null,
    sku: null,
    current: totals,
    previous: previousTotals,
    distribution: { five: 25, four: 8, three: 2, two: 3, one: 2 },
    categories: ['Футболки', 'Худи'],
    themes: [
      {
        theme: 'negative_delivery',
        label: 'Доставка',
        kind: 'negative',
        count: 4,
        sharePercent: 10,
      },
    ],
    series: [
      {
        date: '2026-12-27',
        reviewCount: 4,
        averageRating: 4.5,
        negativeCount: 1,
        questionCount: 2,
      },
    ],
    recentSamples: [
      {
        marketplace: 'wb',
        vendorCode: 'TSH-BASIC-01',
        productTitle: 'Футболка базовая',
        rating: 1,
        snippet: 'Доставка задержалась на неделю',
        createdAt: '2026-12-27T10:00:00Z',
        responded: false,
      },
    ],
    bySku: [
      {
        productId: 'p1',
        marketplace: 'wb',
        vendorCode: 'TSH-BASIC-01',
        title: 'Футболка базовая',
        category: 'Футболки',
        reviewCount: 40,
        averageRating: 4.25,
        positiveCount: 30,
        negativeCount: 6,
        responseRatePercent: 50,
        questionCount: 10,
        answeredQuestionCount: 8,
      },
    ],
    ...overrides,
  };
}

export function createEmptyReviewsResponse(): ReviewsResponse {
  const zero = {
    reviewCount: 0,
    averageRating: null,
    positiveCount: 0,
    negativeCount: 0,
    neutralCount: 0,
    positivePercent: null,
    negativePercent: null,
    responseRatePercent: null,
    averageResponseHours: null,
    questionCount: 0,
    answeredQuestionCount: 0,
    questionAnswerRatePercent: null,
  };
  return createReviewsResponse({
    current: zero,
    previous: zero,
    distribution: { five: 0, four: 0, three: 0, two: 0, one: 0 },
    categories: [],
    themes: [],
    series: [],
    recentSamples: [],
    bySku: [],
  });
}

export function createSearchResponse(overrides: Partial<SearchResponse> = {}): SearchResponse {
  const totals = {
    uniqueQueries: 12,
    impressions: 5000,
    clicks: 500,
    orders: 25,
    revenue: 125000,
    ctrPercent: 10,
    clickToOrderPercent: 5,
    orderSharePercent: 40,
    averagePosition: 12.5,
  };
  const previousTotals = { ...totals, uniqueQueries: 10, impressions: 4000 };
  return {
    from: '2026-11-29',
    to: '2026-12-28',
    previousFrom: '2026-10-30',
    previousTo: '2026-11-28',
    marketplace: null,
    category: null,
    sku: null,
    current: totals,
    previous: previousTotals,
    categories: ['Футболки', 'Худи'],
    series: [
      {
        date: '2026-12-27',
        impressions: 300,
        clicks: 30,
        orders: 2,
        revenue: 10000,
      },
    ],
    topQueries: [
      {
        queryText: 'футболка базовая',
        impressions: 2000,
        clicks: 250,
        orders: 15,
        revenue: 75000,
        ctrPercent: 12.5,
        clickToOrderPercent: 6,
        averagePosition: 8.5,
      },
    ],
    bySku: [
      {
        productId: 'p1',
        marketplace: 'wb',
        vendorCode: 'TSH-BASIC-01',
        title: 'Футболка базовая',
        category: 'Футболки',
        metrics: totals,
      },
    ],
    ...overrides,
  };
}

export function createEmptySearchResponse(): SearchResponse {
  const zero = {
    uniqueQueries: 0,
    impressions: 0,
    clicks: 0,
    orders: 0,
    revenue: 0,
    ctrPercent: null,
    clickToOrderPercent: null,
    orderSharePercent: null,
    averagePosition: null,
  };
  return createSearchResponse({
    current: zero,
    previous: zero,
    categories: [],
    series: [],
    topQueries: [],
    bySku: [],
  });
}

export function createFinanceResponse(overrides: Partial<FinanceResponse> = {}): FinanceResponse {
  const totals = {
    revenue: 100000,
    commission: 15000,
    logistics: 5000,
    storage: 1000,
    acquiring: 500,
    penalties: 200,
    deductions: 300,
    otherDeductions: 100,
    totalDeductions: 22100,
    netRevenue: 77900,
    payouts: 70000,
    cogs: 40000,
    ads: 5000,
    contributionMargin: 32900,
    contributionMarginPercent: 32.9,
    gmvOrdered: 110000,
    gmvBought: 108000,
    ordersCount: 50,
    buyouts: 45,
    unitsBought: 50,
    unitsWithoutCost: 2,
    operationsCount: 60,
  };
  const previousTotals = { ...totals, revenue: 90000, contributionMargin: 28000 };
  const reconciliation = {
    ordersCount: 50,
    ordersGmv: 110000,
    buyouts: 45,
    salesGmv: 108000,
    financeRevenue: 100000,
    financeSalesOperationsCount: 45,
    financeOrdersCount: 45,
    difference: 8000,
    differencePercent: 7.41,
    status: 'mismatch',
  };
  const previousReconciliation = {
    ...reconciliation,
    financeRevenue: 90000,
    difference: 0,
    differencePercent: 0,
    status: 'matched',
  };
  return {
    from: '2026-11-29',
    to: '2026-12-28',
    previousFrom: '2026-10-30',
    previousTo: '2026-11-28',
    marketplace: null,
    category: null,
    sku: null,
    current: totals,
    previous: previousTotals,
    reconciliation,
    previousReconciliation,
    categories: ['Футболки', 'Худи'],
    series: [
      {
        date: '2026-12-27',
        revenue: 100000,
        totalDeductions: 22100,
        netRevenue: 77900,
        cogs: 40000,
        ads: 5000,
        contributionMargin: 32900,
        operationsCount: 60,
      },
    ],
    byOperationType: [
      { operationType: 'sale', label: 'Продажа', count: 45, amount: 100000 },
      { operationType: 'commission', label: 'Комиссия', count: 45, amount: 15000 },
    ],
    bySku: [
      {
        productId: 'p1',
        marketplace: 'wb',
        vendorCode: 'TSH-BASIC-01',
        productExternalId: 'ext-1',
        title: 'Футболка базовая',
        category: 'Футболки',
        revenue: 100000,
        salesRevenue: 100000,
        commission: 15000,
        logistics: 5000,
        storage: 1000,
        acquiring: 500,
        penalties: 200,
        deductions: 300,
        otherDeductions: 100,
        totalDeductions: 22100,
        netRevenue: 77900,
        cogs: 40000,
        ads: 5000,
        contributionMargin: 32900,
        contributionMarginPercent: 32.9,
        unitsBought: 50,
        unitsWithoutCost: 2,
        contributionPerUnit: 658,
      },
    ],
    operations: [
      {
        operationDate: '2026-12-27T10:00:00Z',
        marketplace: 'wb',
        operationType: 'sale',
        operationTypeLabel: 'Продажа',
        orderNumber: 'ORD-1',
        vendorCode: 'TSH-BASIC-01',
        amount: 100000,
      },
    ],
    ...overrides,
  };
}

export function createEmptyFinanceResponse(): FinanceResponse {
  const zero = {
    revenue: 0,
    commission: 0,
    logistics: 0,
    storage: 0,
    acquiring: 0,
    penalties: 0,
    deductions: 0,
    otherDeductions: 0,
    totalDeductions: 0,
    netRevenue: 0,
    payouts: 0,
    cogs: 0,
    ads: 0,
    contributionMargin: 0,
    contributionMarginPercent: null,
    gmvOrdered: 0,
    gmvBought: 0,
    ordersCount: 0,
    buyouts: 0,
    unitsBought: 0,
    unitsWithoutCost: 0,
    operationsCount: 0,
  };
  const zeroReconciliation = {
    ordersCount: 0,
    ordersGmv: 0,
    buyouts: 0,
    salesGmv: 0,
    financeRevenue: 0,
    financeSalesOperationsCount: 0,
    financeOrdersCount: null,
    difference: 0,
    differencePercent: null,
    status: 'unavailable',
  };
  return createFinanceResponse({
    current: zero,
    previous: zero,
    reconciliation: zeroReconciliation,
    previousReconciliation: zeroReconciliation,
    categories: [],
    series: [],
    byOperationType: [],
    bySku: [],
    operations: [],
  });
}

export function createSuppliesResponse(
  overrides: Partial<SuppliesResponse> = {},
): SuppliesResponse {
  const totals = {
    supplyCount: 3,
    plannedUnits: 300,
    acceptedUnits: 280,
    rejectedUnits: 20,
    discrepancyUnits: 20,
    acceptedSupplyCount: 2,
    onTimeSupplyCount: 2,
    acceptanceRatePercent: 93.33,
    onTimePercent: 66.67,
    averageAcceptanceDays: 2.5,
  };
  const previousTotals = { ...totals, supplyCount: 2, plannedUnits: 200 };
  return {
    from: '2026-11-29',
    to: '2026-12-28',
    previousFrom: '2026-10-30',
    previousTo: '2026-11-28',
    marketplace: null,
    warehouse: null,
    current: totals,
    previous: previousTotals,
    warehouses: ['Коледино', 'Хоругвино'],
    series: [
      {
        date: '2026-12-27',
        supplyCount: 1,
        plannedUnits: 100,
        acceptedUnits: 95,
        rejectedUnits: 5,
      },
    ],
    byStatus: [
      {
        status: 'accepted',
        label: 'Принята',
        count: 2,
        plannedUnits: 200,
        acceptedUnits: 190,
        rejectedUnits: 10,
      },
    ],
    byWarehouse: [
      {
        warehouse: 'Коледино',
        supplyCount: 2,
        plannedUnits: 200,
        acceptedUnits: 190,
        rejectedUnits: 10,
        acceptanceRatePercent: 95,
      },
    ],
    supplies: [
      {
        marketplace: 'wb',
        number: 'SUP-1',
        status: 'accepted',
        statusLabel: 'Принята',
        warehouse: 'Коледино',
        plannedAt: '2026-12-20T08:00:00Z',
        shippedAt: '2026-12-20T10:00:00Z',
        acceptedAt: '2026-12-22T10:00:00Z',
        plannedUnits: 100,
        acceptedUnits: 95,
        rejectedUnits: 5,
        discrepancyUnits: 5,
        onTime: true,
      },
    ],
    ...overrides,
  };
}

export function createEmptySuppliesResponse(): SuppliesResponse {
  const zero = {
    supplyCount: 0,
    plannedUnits: 0,
    acceptedUnits: 0,
    rejectedUnits: 0,
    discrepancyUnits: 0,
    acceptedSupplyCount: 0,
    onTimeSupplyCount: 0,
    acceptanceRatePercent: null,
    onTimePercent: null,
    averageAcceptanceDays: null,
  };
  return createSuppliesResponse({
    current: zero,
    previous: zero,
    warehouses: [],
    series: [],
    byStatus: [],
    byWarehouse: [],
    supplies: [],
  });
}

export function createPricesResponse(overrides: Partial<PricesResponse> = {}): PricesResponse {
  return {
    from: '2026-11-29',
    to: '2026-12-28',
    marketplace: null,
    category: null,
    sku: null,
    totals: {
      productsCount: 2,
      productsWithCompetitorData: 1,
      productsWithOwnPrice: 2,
      averageOwnPrice: 1000,
      averageDiscountPercent: 10,
      averageCompetitorPrice: 950,
      averagePriceIndexPercent: 105.26,
      cheaperCount: 0,
      equalCount: 0,
      moreExpensiveCount: 1,
    },
    competitorDataAvailable: true,
    categories: ['Посуда', 'Футболки'],
    competitors: ['Конкурент А'],
    series: [
      {
        date: '2026-12-27',
        averageOwnPrice: 1000,
        averageCompetitorPrice: 950,
        productsCount: 2,
      },
    ],
    products: [
      {
        productId: 'p1',
        marketplace: 'ozon',
        vendorCode: 'OZ-1',
        productExternalId: 'ext-oz-1',
        title: 'Кружка керамическая',
        category: 'Посуда',
        ownPrice: 1000,
        priceBeforeDiscount: 1100,
        discountPercent: 9.09,
        competitorMinPrice: 900,
        competitorAveragePrice: 950,
        competitorMaxPrice: 1000,
        cheapestCompetitorName: 'Конкурент А',
        priceIndexPercent: 105.26,
        status: 'more_expensive',
        competitorCount: 1,
      },
    ],
    ...overrides,
  };
}

export function createEmptyPricesResponse(): PricesResponse {
  const zero = {
    productsCount: 0,
    productsWithCompetitorData: 0,
    productsWithOwnPrice: 0,
    averageOwnPrice: null,
    averageDiscountPercent: null,
    averageCompetitorPrice: null,
    averagePriceIndexPercent: null,
    cheaperCount: 0,
    equalCount: 0,
    moreExpensiveCount: 0,
  };
  return createPricesResponse({
    totals: zero,
    competitorDataAvailable: false,
    categories: [],
    competitors: [],
    series: [],
    products: [],
  });
}
