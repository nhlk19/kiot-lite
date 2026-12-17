using KiotLite.Web.Domain.Common;
using KiotLite.Web.Domain.Enums;
using KiotLite.Web.Services;
using KiotLite.Web.Validators;

namespace KiotLite.Tests.Unit;

public sealed class ValidatorTests
{
    [Fact]
    public void SaveProductValidator_RejectsLongFields_OverMaxQty_AndDuplicateDefaultPurchaseUom()
    {
        var v = new SaveProductValidator();

        var longName = new SaveProductRequest(
            null,
            new string('A', 51),
            new string('B', 256),
            null,
            new string('L', 101),
            "Cái",
            0m,
            ValidationLimits.MaxQty + 1m,
            null,
            [
                new ProductUomInput(null, "Cái", 1m, true, null, true, true, []),
                new ProductUomInput(null, "Thùng", 24m, false, null, true, true, [])
            ],
            [],
            []);

        var res = v.Validate(longName);
        Assert.False(res.IsValid);
        Assert.Contains(res.Errors, e => e.PropertyName == nameof(SaveProductRequest.Sku));
        Assert.Contains(res.Errors, e => e.PropertyName == nameof(SaveProductRequest.Name));
        Assert.Contains(res.Errors, e => e.PropertyName == nameof(SaveProductRequest.StorageLocation));
        Assert.Contains(res.Errors, e => e.PropertyName == nameof(SaveProductRequest.MaxStock));
        Assert.Contains(res.Errors, e => e.PropertyName == nameof(SaveProductRequest.Uoms));
    }

    [Fact]
    public void SalesValidators_RejectSubUnitRoundToZero_CashTenderedLessThanAmount_AndOverMaxVnd()
    {
        var v = new SaveSalesOrderValidator();
        var req = new SaveSalesOrderRequest(
            null,
            1L,
            null,
            DiscountTypes.Amount,
            0m,
            false,
            false,
            null,
            null,
            [new SalesOrderItemInput(1L, 1L, 0.00001m, ValidationLimits.MaxVnd + 1m, true)],
            [
                new WalletPaymentInput(1L, 0.4m, null),
                new WalletPaymentInput(1L, 50_000m, 40_000m)
            ]);

        var res = v.Validate(req);
        Assert.False(res.IsValid);
        Assert.Contains(res.Errors, e => e.ErrorMessage.Contains("Số lượng bán"));
        Assert.Contains(res.Errors, e => e.ErrorMessage.Contains("Đơn giá"));
        Assert.Contains(res.Errors, e => e.ErrorMessage.Contains("Số tiền thanh toán"));
        Assert.Contains(res.Errors, e => e.ErrorMessage.Contains("Tiền khách đưa"));
    }

    [Fact]
    public void PurchaseOrderAndPhase4Validators_EnforceDuplicateAllocations_AndBounds()
    {
        var poValidator = new SavePurchaseOrderValidator();
        var badPo = new SavePurchaseOrderRequest(
            null,
            1L,
            new DateOnly(2026, 1, 10),
            new DateOnly(2026, 1, 9), // DueDate < OrderDate
            PurchaseAllocationMethods.ByValue,
            DiscountTypes.Percent,
            101m,
            null,
            [new PurchaseOrderItemInput(1L, 1L, 1m, 100_000m, DiscountTypes.Amount, 0m)],
            [],
            [new WalletPaymentInput(1L, 50_000m, 40_000m)]); // CashTendered < Amount

        var poRes = poValidator.Validate(badPo);
        Assert.False(poRes.IsValid);
        Assert.Contains(poRes.Errors, e => e.PropertyName == nameof(SavePurchaseOrderRequest.DueDate));
        Assert.Contains(poRes.Errors, e => e.PropertyName == nameof(SavePurchaseOrderRequest.OrderDiscountValue));
        Assert.Contains(poRes.Errors, e => e.ErrorMessage.Contains("Tiền khách đưa"));

        var collectValidator = new CollectCustomerDebtValidator();
        var dupCollect = new CollectCustomerDebtRequest(
            1L,
            "MANUAL",
            [new WalletPaymentInput(1L, 50_000m)],
            [
                new ManualOrderAllocationInput(10L, 25_000m),
                new ManualOrderAllocationInput(10L, 25_000m)
            ],
            null);

        var cRes = collectValidator.Validate(dupCollect);
        Assert.False(cRes.IsValid);
        Assert.Contains(cRes.Errors, e => e.ErrorMessage.Contains("trùng"));

        var custValidator = new SaveCustomerValidator();
        var badCust = new SaveCustomerValidator().Validate(
            new SaveCustomerRequest(new string('C', 201), new string('9', 31), 1L, null, 150m, -1m, 5000));
        Assert.False(badCust.IsValid);

        var supRes = new SaveSupplierValidator().Validate(
            new SaveSupplierRequest(new string('S', 201), new string('8', 31), null, null, 5000));
        Assert.False(supRes.IsValid);
    }
}
