using FluentValidation;
using KiotLite.Web.Domain.Common;
using KiotLite.Web.Domain.Enums;
using KiotLite.Web.Services;

namespace KiotLite.Web.Validators;

public sealed class SaveSalesOrderValidator : AbstractValidator<SaveSalesOrderRequest>
{
    public SaveSalesOrderValidator()
    {
        RuleFor(x => x.CustomerId)
            .GreaterThan(0).WithMessage("Vui lòng chọn khách hàng.");

        RuleFor(x => x.DueDate)
            .Must(ValidationLimits.IsValidOptionalDate)
            .WithMessage("Ngày hẹn trả nợ không hợp lệ.");

        RuleFor(x => x.OrderDiscountType)
            .Must(t => t is DiscountTypes.Amount or DiscountTypes.Percent)
            .WithMessage("Loại chiết khấu đơn không hợp lệ.");

        RuleFor(x => x.OrderDiscountValue)
            .GreaterThanOrEqualTo(0m).WithMessage("Chiết khấu đơn không được âm.")
            .LessThanOrEqualTo(ValidationLimits.MaxVnd).WithMessage("Chiết khấu đơn vượt giới hạn.");

        RuleFor(x => x.OrderDiscountValue)
            .LessThanOrEqualTo(100m)
            .When(x => x.OrderDiscountType == DiscountTypes.Percent)
            .WithMessage("Chiết khấu phần trăm đơn không được vượt quá 100%.");

        RuleFor(x => x.Items)
            .Cascade(CascadeMode.Stop)
            .NotNull().WithMessage("Đơn hàng phải có ít nhất 1 sản phẩm.")
            .NotEmpty().WithMessage("Đơn hàng phải có ít nhất 1 sản phẩm.");

        RuleForEach(x => x.Items).ChildRules(item =>
        {
            item.RuleFor(i => i.ProductId).GreaterThan(0).WithMessage("Sản phẩm không hợp lệ.");
            item.RuleFor(i => i.UomId).GreaterThan(0).WithMessage("Đơn vị tính không hợp lệ.");
            item.RuleFor(i => i.Qty)
                .Must(q => MoneyMath.RoundQty(q) > 0m).WithMessage("Số lượng bán phải lớn hơn 0.")
                .LessThanOrEqualTo(ValidationLimits.MaxQty).WithMessage("Số lượng bán vượt giới hạn.");
            item.RuleFor(i => i.UnitPrice)
                .GreaterThanOrEqualTo(0m).WithMessage("Đơn giá không được âm.")
                .LessThanOrEqualTo(ValidationLimits.MaxVnd).WithMessage("Đơn giá vượt giới hạn.");
            item.RuleFor(i => i.LineDiscountType)
                .Must(t => t is DiscountTypes.Amount or DiscountTypes.Percent)
                .WithMessage("Loại chiết khấu dòng không hợp lệ.");
            item.RuleFor(i => i.LineDiscountValue)
                .GreaterThanOrEqualTo(0m).WithMessage("Chiết khấu dòng không được âm.")
                .LessThanOrEqualTo(ValidationLimits.MaxVnd).WithMessage("Chiết khấu dòng vượt giới hạn.");
            item.RuleFor(i => i.LineDiscountValue)
                .LessThanOrEqualTo(100m)
                .When(i => i.LineDiscountType == DiscountTypes.Percent)
                .WithMessage("Chiết khấu phần trăm dòng không được vượt quá 100%.");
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

public sealed class QuickCreateCustomerValidator : AbstractValidator<QuickCreateCustomerRequest>
{
    public QuickCreateCustomerValidator()
    {
        RuleFor(x => x.Name)
            .NotEmpty().WithMessage("Vui lòng nhập tên khách hàng.")
            .MaximumLength(200).WithMessage("Tên khách hàng tối đa 200 ký tự.");

        RuleFor(x => x.Phone)
            .NotEmpty().WithMessage("Vui lòng nhập số điện thoại.")
            .MaximumLength(30).WithMessage("Số điện thoại tối đa 30 ký tự.");

        RuleFor(x => x.GroupId)
            .GreaterThan(0).WithMessage("Vui lòng chọn nhóm khách hàng.");
    }
}

public sealed class CompleteSalesReturnValidator : AbstractValidator<CompleteSalesReturnRequest>
{
    public CompleteSalesReturnValidator()
    {
        RuleFor(x => x.SalesOrderId)
            .GreaterThan(0).WithMessage("Đơn bán hàng gốc không hợp lệ.");

        RuleFor(x => x.RefundMode)
            .Must(m => m is SalesReturnRefundModes.OffsetAr
                or SalesReturnRefundModes.CustomerCredit
                or SalesReturnRefundModes.Refund)
            .WithMessage("Hình thức xử lý tiền trả hàng không hợp lệ.");

        RuleFor(x => x.Items)
            .Cascade(CascadeMode.Stop)
            .NotNull().WithMessage("Phiếu trả hàng phải có ít nhất 1 dòng trả.")
            .NotEmpty().WithMessage("Phiếu trả hàng phải có ít nhất 1 dòng trả.");

        RuleForEach(x => x.Items).ChildRules(item =>
        {
            item.RuleFor(i => i.SalesOrderItemId).GreaterThan(0).WithMessage("Dòng hàng gốc không hợp lệ.");
            item.RuleFor(i => i.UomId).GreaterThan(0).WithMessage("Đơn vị tính trả không hợp lệ.");
            item.RuleFor(i => i.Qty)
                .Must(q => MoneyMath.RoundQty(q) > 0m).WithMessage("Số lượng trả phải lớn hơn 0.")
                .LessThanOrEqualTo(ValidationLimits.MaxQty).WithMessage("Số lượng trả vượt giới hạn.");
            item.RuleFor(i => i.ReturnUnitPrice)
                .GreaterThanOrEqualTo(0m).WithMessage("Đơn giá hoàn không được âm.")
                .LessThanOrEqualTo(ValidationLimits.MaxVnd).WithMessage("Đơn giá hoàn vượt giới hạn.");
        });

        RuleForEach(x => x.Payments).ChildRules(pay =>
        {
            pay.RuleFor(p => p.FundAccountId).GreaterThan(0).WithMessage("Ví hoàn tiền không hợp lệ.");
            pay.RuleFor(p => p.Amount)
                .Must(a => MoneyMath.RoundVnd(a) > 0m).WithMessage("Số tiền hoàn phải lớn hơn 0.")
                .LessThanOrEqualTo(ValidationLimits.MaxVnd).WithMessage("Số tiền hoàn vượt giới hạn.");
        });
    }
}
