using MpAnalytics.Core.Orders;
using MpAnalytics.Core.Sales;

namespace MpAnalytics.UnitTests.Orders;

public sealed class LineQuantityTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 27, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void OrderItem_StoresPositiveQuantity()
    {
        var item = OrderItem.Create(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            "item-1",
            CreateOrderDetails(quantity: 2),
            Now);

        Assert.Equal(2, item.Quantity);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void OrderItem_RejectsNonPositiveQuantity(int quantity)
    {
        var exception = Assert.Throws<ArgumentOutOfRangeException>(() => OrderItem.Create(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            "item-1",
            CreateOrderDetails(quantity),
            Now));

        Assert.Equal("details", exception.ParamName);
    }

    [Fact]
    public void OrderItem_UpdateDetailsValidatesQuantityBeforeChangingState()
    {
        var item = OrderItem.Create(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            "item-1",
            CreateOrderDetails(quantity: 2),
            Now);

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            item.UpdateDetails(CreateOrderDetails(quantity: 0), Now.AddMinutes(1)));
        Assert.Equal(2, item.Quantity);

        item.UpdateDetails(CreateOrderDetails(quantity: 3), Now.AddMinutes(2));
        Assert.Equal(3, item.Quantity);
    }

    [Fact]
    public void Sale_StoresPositiveQuantityAndNegativeStornoQuantity()
    {
        var sale = Sale.Create(
            Guid.CreateVersion7(),
            "sale-1",
            CreateSaleDetails(quantity: 2, isStorno: false),
            Now);
        var storno = Sale.Create(
            Guid.CreateVersion7(),
            "sale-2",
            CreateSaleDetails(quantity: -1, isStorno: true),
            Now);

        Assert.Equal(2, sale.Quantity);
        Assert.Equal(-1, storno.Quantity);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(0, true)]
    [InlineData(-1, false)]
    [InlineData(1, true)]
    public void Sale_RejectsInvalidQuantitySign(int quantity, bool isStorno)
    {
        var exception = Assert.Throws<ArgumentOutOfRangeException>(() => Sale.Create(
            Guid.CreateVersion7(),
            "sale-1",
            CreateSaleDetails(quantity, isStorno),
            Now));

        Assert.Equal("details", exception.ParamName);
    }

    [Fact]
    public void Sale_UpdateDetailsUpdatesQuantityAndValidatesSign()
    {
        var sale = Sale.Create(
            Guid.CreateVersion7(),
            "sale-1",
            CreateSaleDetails(quantity: 1, isStorno: false),
            Now);

        Assert.Throws<ArgumentOutOfRangeException>(() => sale.UpdateDetails(
            CreateSaleDetails(quantity: -1, isStorno: false),
            Now.AddMinutes(1)));
        Assert.Equal(1, sale.Quantity);

        sale.UpdateDetails(CreateSaleDetails(quantity: -2, isStorno: true), Now.AddMinutes(2));
        Assert.Equal(-2, sale.Quantity);
        Assert.True(sale.IsStorno);
    }

    private static OrderItemDetails CreateOrderDetails(int quantity)
        => new(
            Guid.CreateVersion7(),
            "SKU-1",
            "2000000000001",
            quantity,
            Now,
            Now,
            IsCanceled: false,
            CanceledAt: null,
            TotalPrice: 1000m,
            DiscountPercent: 10m,
            Spp: 5m,
            FinishedPrice: 855m,
            PriceWithDiscount: 900m,
            OrderType: "FBS",
            Sticker: null,
            WarehouseName: "Коледино");

    private static SaleDetails CreateSaleDetails(int quantity, bool isStorno)
        => new(
            OrderNumber: "order-1",
            OrderItemExternalId: "item-1",
            ProductId: Guid.CreateVersion7(),
            VendorCode: "SKU-1",
            Barcode: "2000000000001",
            Quantity: quantity,
            SoldAt: Now,
            LastChangeAt: Now,
            TotalPrice: 1000m,
            DiscountPercent: 10m,
            Spp: 5m,
            FinishedPrice: 855m,
            PriceWithDiscount: 900m,
            ForPay: 700m,
            IsStorno: isStorno,
            OrderType: "FBS",
            Sticker: null,
            WarehouseName: "Коледино");
}
