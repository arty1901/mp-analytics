namespace MpAnalytics.Core.Catalog;

public enum ProductLinkStatus
{
    Suggested,
    Confirmed,
    Unlinked,
}

public enum ProductLinkMatchRule
{
    VendorCode,
    Barcode,
    Manual,
}
