using FluentValidation;
using KiotLite.Web.Domain.Common;
using KiotLite.Web.Domain.Enums;
using KiotLite.Web.Services;

namespace KiotLite.Web.Validators;

public sealed class CompletePurchaseReturnValidator : AbstractValidator<CompletePurchaseReturnRequest>
{
    public CompletePurchaseReturnValidator()
    {
        RuleFor(x => x.SupplierId)
            .GreaterThan(0).WithMessage("Vui lòng chọn Nhà cung cấp.");

        RuleFor(x => x.ReturnDate)
            .Must(ValidationLimits.IsValidBusinessDate)
            .WithMessage("Ngày trả hàng NCC không hợp lệ.");

        RuleFor(x => x.SettlementMode)
            .Must(m => m is PurchaseReturnSettlementModes.OffsetAp or PurchaseReturnSettlementModes.CashRefund)
            .WithMessage("Hình thức xử lý tiền hoàn không hợp lệ.");

        RuleFor(x => x.FundAccountId)
            .Must((req, fid) => req.SettlementMode != PurchaseReturnSettlementModes.CashRefund
                               || req.Items.Sum(i => MoneyMath.RoundVnd(MoneyMath.RoundQty(i.Qty) * MoneyMath.RoundVnd(i.ReturnUnitPrice))) <= 0m
                               || (fid.HasValue && fid.Value > 0))
            .WithMessage("Vui lòng chọn ví nhận tiền hoàn từ NCC.");

        RuleFor(x => x.Items)
            .Cascade(CascadeMode.Stop)
            .NotNull().WithMessage("Phiếu trả hàng NCC phải có ít nhất 1 dòng hàng.")
            .NotEmpty().WithMessage("Phiếu trả hàng NCC phải có ít nhất 1 dòng hàng.");

        RuleForEach(x => x.Items).ChildRules(item =>
        {
            item.RuleFor(i => i.ProductId).GreaterThan(0).WithMessage("Dòng hàng thiếu sản phẩm.");
            item.RuleFor(i => i.UomId).GreaterThan(0).WithMessage("Dòng hàng thiếu đơn vị tính.");
            item.RuleFor(i => i.Qty)
                .Must(q => MoneyMath.RoundQty(q) > 0m).WithMessage("Số lượng trả phải lớn hơn 0.")
                .LessThanOrEqualTo(ValidationLimits.MaxQty).WithMessage("Số lượng trả vượt giới hạn.");
            item.RuleFor(i => i.ReturnUnitPrice)
                .GreaterThanOrEqualTo(0m).WithMessage("Đơn giá NCC nhận lại không được âm.")
                .LessThanOrEqualTo(ValidationLimits.MaxVnd).WithMessage("Đơn giá hoàn vượt giới hạn.");
        });
    }
}
