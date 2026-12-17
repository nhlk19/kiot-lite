using FluentValidation;
using KiotLite.Web.Domain.Common;
using KiotLite.Web.Domain.Enums;
using KiotLite.Web.Services;

namespace KiotLite.Web.Validators;

public sealed class SavePurchaseOrderValidator : AbstractValidator<SavePurchaseOrderRequest>
{
    public SavePurchaseOrderValidator()
    {
        RuleFor(x => x.SupplierId)
            .GreaterThan(0).WithMessage("Vui lòng chọn Nhà cung cấp.");

        RuleFor(x => x.OrderDate)
            .Must(ValidationLimits.IsValidBusinessDate)
            .WithMessage("Ngày chứng từ nhập hàng không hợp lệ.");

        RuleFor(x => x.DueDate)
            .Must((req, due) => ValidationLimits.IsValidOptionalDate(due) && (!due.HasValue || due.Value >= req.OrderDate))
            .WithMessage("Ngày hẹn thanh toán phải từ ngày nhập hàng trở đi.");

        RuleFor(x => x.AllocationMethod)
            .Must(m => m is PurchaseAllocationMethods.ByValue or PurchaseAllocationMethods.ByQuantity)
            .WithMessage("Phương thức phân bổ chi phí mua hàng không hợp lệ.");

        RuleFor(x => x.OrderDiscountType)
            .Must(t => t is DiscountTypes.Amount or DiscountTypes.Percent)
            .WithMessage("Loại chiết khấu tổng phiếu không hợp lệ.");

        RuleFor(x => x.OrderDiscountValue)
            .GreaterThanOrEqualTo(0m).WithMessage("Chiết khấu tổng phiếu không được âm.")
            .LessThanOrEqualTo(ValidationLimits.MaxVnd).WithMessage("Chiết khấu tổng phiếu vượt giới hạn.")
            .Must((req, v) => req.OrderDiscountType != DiscountTypes.Percent || v <= 100m)
            .WithMessage("Chiết khấu % tổng phiếu tối đa là 100%.");

        RuleFor(x => x.Items)
            .Cascade(CascadeMode.Stop)
            .NotNull().WithMessage("Phiếu nhập kho phải có ít nhất 1 dòng hàng.")
            .NotEmpty().WithMessage("Phiếu nhập kho phải có ít nhất 1 dòng hàng.");

        RuleForEach(x => x.Items).ChildRules(item =>
        {
            item.RuleFor(i => i.ProductId).GreaterThan(0).WithMessage("Dòng hàng thiếu sản phẩm.");
            item.RuleFor(i => i.UomId).GreaterThan(0).WithMessage("Dòng hàng thiếu đơn vị tính.");
            item.RuleFor(i => i.Qty)
                .Must(q => MoneyMath.RoundQty(q) > 0m).WithMessage("Số lượng nhập phải lớn hơn 0.")
                .LessThanOrEqualTo(ValidationLimits.MaxQty).WithMessage("Số lượng nhập vượt giới hạn.");
            item.RuleFor(i => i.VendorCost)
                .GreaterThanOrEqualTo(0m).WithMessage("Giá nhập NCC không được âm.")
                .LessThanOrEqualTo(ValidationLimits.MaxVnd).WithMessage("Giá nhập NCC vượt giới hạn.");
            item.RuleFor(i => i.ItemDiscountType)
                .Must(t => t is DiscountTypes.Amount or DiscountTypes.Percent)
                .WithMessage("Loại chiết khấu dòng hàng không hợp lệ.");
            item.RuleFor(i => i.ItemDiscountValue)
                .GreaterThanOrEqualTo(0m).WithMessage("Chiết khấu dòng không được âm.")
                .LessThanOrEqualTo(ValidationLimits.MaxVnd).WithMessage("Chiết khấu dòng vượt giới hạn.")
                .Must((i, v) => i.ItemDiscountType != DiscountTypes.Percent || v <= 100m)
                .WithMessage("Chiết khấu % dòng hàng tối đa là 100%.");
        });

        RuleForEach(x => x.Costs).ChildRules(cost =>
        {
            cost.RuleFor(c => c.CostType)
                .NotEmpty().WithMessage("Loại chi phí không được để trống.")
                .MaximumLength(150).WithMessage("Tên loại chi phí tối đa 150 ký tự.");
            cost.RuleFor(c => c.Amount)
                .GreaterThanOrEqualTo(0m).WithMessage("Số tiền chi phí không được âm.")
                .LessThanOrEqualTo(ValidationLimits.MaxVnd).WithMessage("Số tiền chi phí vượt giới hạn.");
            cost.RuleFor(c => c.PaidTo)
                .Must(p => p is PurchaseCostPaidTo.Carrier or PurchaseCostPaidTo.Supplier)
                .WithMessage("Bên nhận chi phí không hợp lệ.");
            cost.RuleFor(c => c.FundAccountId)
                .Must((c, fid) => c.PaidTo != PurchaseCostPaidTo.Carrier || c.Amount <= 0m || (fid.HasValue && fid.Value > 0))
                .WithMessage("Chi phí trả riêng nhà xe/bốc xếp bắt buộc phải chọn ví thanh toán ngay.");
        });

        RuleForEach(x => x.Payments).ChildRules(pay =>
        {
            pay.RuleFor(p => p.FundAccountId).GreaterThan(0).WithMessage("Ví thanh toán không hợp lệ.");
            pay.RuleFor(p => p.Amount)
                .Must(a => MoneyMath.RoundVnd(a) > 0m).WithMessage("Số tiền thanh toán phải lớn hơn 0.")
                .LessThanOrEqualTo(ValidationLimits.MaxVnd).WithMessage("Số tiền thanh toán vượt giới hạn.");
            pay.RuleFor(p => p.CashTendered)
                .Must((p, ct) => !ct.HasValue || (ct.Value <= ValidationLimits.MaxVnd && MoneyMath.RoundVnd(ct.Value) >= MoneyMath.RoundVnd(p.Amount)))
                .WithMessage("Tiền khách đưa không được nhỏ hơn số tiền thanh toán.");
        });
    }
}
