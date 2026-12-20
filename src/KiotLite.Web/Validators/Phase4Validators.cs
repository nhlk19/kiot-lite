using FluentValidation;
using KiotLite.Web.Domain.Common;
using KiotLite.Web.Domain.Enums;
using KiotLite.Web.Services;

namespace KiotLite.Web.Validators;

public sealed class SaveCustomerValidator : AbstractValidator<SaveCustomerRequest>
{
    public SaveCustomerValidator()
    {
        RuleFor(x => x.Name)
            .NotEmpty().WithMessage("Vui lòng nhập tên khách hàng.")
            .MaximumLength(200).WithMessage("Tên khách hàng tối đa 200 ký tự.");

        RuleFor(x => x.Phone)
            .MaximumLength(30).WithMessage("Số điện thoại tối đa 30 ký tự.");

        RuleFor(x => x.GroupId)
            .GreaterThan(0).WithMessage("Vui lòng chọn nhóm khách hàng.");

        RuleFor(x => x.FixedDiscountPct)
            .InclusiveBetween(0m, 100m).WithMessage("% giảm giá cố định phải từ 0 đến 100%.");

        RuleFor(x => x.CreditLimit)
            .GreaterThanOrEqualTo(0m).WithMessage("Giới hạn nợ không được âm.")
            .LessThanOrEqualTo(ValidationLimits.MaxVnd).WithMessage("Giới hạn nợ vượt giới hạn.");

        RuleFor(x => x.DefaultPaymentDays)
            .InclusiveBetween(0, ValidationLimits.MaxPaymentDays)
            .WithMessage($"Số ngày cho nợ mặc định phải từ 0 đến {ValidationLimits.MaxPaymentDays} ngày.");
    }
}

public sealed class CollectCustomerDebtValidator : AbstractValidator<CollectCustomerDebtRequest>
{
    public CollectCustomerDebtValidator()
    {
        RuleFor(x => x.CustomerId)
            .GreaterThan(0).WithMessage("Khách hàng không hợp lệ.");

        RuleFor(x => x.Mode)
            .Must(m => m is "FIFO" or "MANUAL")
            .WithMessage("Cách trừ nợ không hợp lệ.");

        RuleFor(x => x.Payments)
            .Cascade(CascadeMode.Stop)
            .NotNull().WithMessage("Vui lòng chọn ít nhất 1 ví nhận tiền.")
            .NotEmpty().WithMessage("Vui lòng chọn ít nhất 1 ví nhận tiền.");

        RuleForEach(x => x.Payments).ChildRules(pay =>
        {
            pay.RuleFor(p => p.FundAccountId).GreaterThan(0).WithMessage("Ví nhận tiền không hợp lệ.");
            pay.RuleFor(p => p.Amount)
                .Must(a => MoneyMath.RoundVnd(a) > 0m).WithMessage("Số tiền thu vào ví phải lớn hơn 0.")
                .LessThanOrEqualTo(ValidationLimits.MaxVnd).WithMessage("Số tiền thu vượt giới hạn.");
            pay.RuleFor(p => p.CashTendered)
                .Must((p, ct) => !ct.HasValue || (ct.Value <= ValidationLimits.MaxVnd && MoneyMath.RoundVnd(ct.Value) >= MoneyMath.RoundVnd(p.Amount)))
                .WithMessage("Tiền khách đưa không được nhỏ hơn số tiền thanh toán.");
        });

        RuleFor(x => x.Allocations)
            .Cascade(CascadeMode.Stop)
            .NotNull().When(x => x.Mode == "MANUAL")
            .NotEmpty().When(x => x.Mode == "MANUAL")
            .WithMessage("Vui lòng chọn ít nhất 1 đơn hàng để trừ nợ.")
            .Must(allocs => allocs.Select(a => a.OrderId).Distinct().Count() == allocs.Count)
            .When(x => x.Mode == "MANUAL" && x.Allocations is not null)
            .WithMessage("Không được chọn trùng cùng 1 đơn hàng.");

        When(x => x.Mode == "MANUAL" && x.Allocations is not null, () =>
        {
            RuleForEach(x => x.Allocations).ChildRules(alloc =>
            {
                alloc.RuleFor(a => a.OrderId).GreaterThan(0).WithMessage("Đơn hàng không hợp lệ.");
                alloc.RuleFor(a => a.Amount)
                    .Must(a => MoneyMath.RoundVnd(a) > 0m).WithMessage("Số tiền trừ nợ từng đơn phải lớn hơn 0.")
                    .LessThanOrEqualTo(ValidationLimits.MaxVnd).WithMessage("Số tiền trừ nợ vượt giới hạn.");
            });
        });
    }
}

public sealed class SaveSupplierValidator : AbstractValidator<SaveSupplierRequest>
{
    public SaveSupplierValidator()
    {
        RuleFor(x => x.Name)
            .NotEmpty().WithMessage("Vui lòng nhập tên Nhà cung cấp.")
            .MaximumLength(200).WithMessage("Tên Nhà cung cấp tối đa 200 ký tự.");

        RuleFor(x => x.Phone)
            .MaximumLength(30).WithMessage("Số điện thoại tối đa 30 ký tự.");

        RuleFor(x => x.DefaultPaymentDays)
            .InclusiveBetween(0, ValidationLimits.MaxPaymentDays)
            .WithMessage($"Kỳ hạn thanh toán mặc định phải từ 0 đến {ValidationLimits.MaxPaymentDays} ngày.");
    }
}

public sealed class PaySupplierDebtValidator : AbstractValidator<PaySupplierDebtRequest>
{
    public PaySupplierDebtValidator()
    {
        RuleFor(x => x.SupplierId)
            .GreaterThan(0).WithMessage("Nhà cung cấp không hợp lệ.");

        RuleFor(x => x.Allocations)
            .Cascade(CascadeMode.Stop)
            .NotNull().WithMessage("Vui lòng nhập số tiền trả cho ít nhất 1 phiếu nhập.")
            .NotEmpty().WithMessage("Vui lòng nhập số tiền trả cho ít nhất 1 phiếu nhập.")
            .Must(allocs => allocs.Select(a => a.PurchaseOrderId).Distinct().Count() == allocs.Count)
            .WithMessage("Không được trùng lặp phiếu nhập trong cùng đợt trả nợ.");

        RuleForEach(x => x.Allocations).ChildRules(alloc =>
        {
            alloc.RuleFor(a => a.PurchaseOrderId).GreaterThan(0).WithMessage("Phiếu nhập không hợp lệ.");
            alloc.RuleFor(a => a.Amount)
                .Must(a => MoneyMath.RoundVnd(a) > 0m).WithMessage("Số tiền trả cho phiếu nhập phải lớn hơn 0.")
                .LessThanOrEqualTo(ValidationLimits.MaxVnd).WithMessage("Số tiền trả vượt giới hạn.");
        });

        RuleFor(x => x.Payments)
            .Cascade(CascadeMode.Stop)
            .NotNull().WithMessage("Vui lòng chọn ít nhất 1 ví chi tiền.")
            .NotEmpty().WithMessage("Vui lòng chọn ít nhất 1 ví chi tiền.");

        RuleForEach(x => x.Payments).ChildRules(pay =>
        {
            pay.RuleFor(p => p.FundAccountId).GreaterThan(0).WithMessage("Ví chi tiền không hợp lệ.");
            pay.RuleFor(p => p.Amount)
                .Must(a => MoneyMath.RoundVnd(a) > 0m).WithMessage("Số tiền chi từ ví phải lớn hơn 0.")
                .LessThanOrEqualTo(ValidationLimits.MaxVnd).WithMessage("Số tiền chi vượt giới hạn.");
        });
    }
}

public sealed class CreateCashVoucherValidator : AbstractValidator<CreateCashVoucherRequest>
{
    public CreateCashVoucherValidator()
    {
        RuleFor(x => x.FundAccountId)
            .GreaterThan(0).WithMessage("Vui lòng chọn ví tiền.");

        RuleFor(x => x.Amount)
            .Must(a => MoneyMath.RoundVnd(a) > 0m).WithMessage("Số tiền thu/chi phải lớn hơn 0.")
            .LessThanOrEqualTo(ValidationLimits.MaxVnd).WithMessage("Số tiền thu/chi vượt giới hạn.");

        RuleFor(x => x.TxDate)
            .Must(ValidationLimits.IsValidOptionalDate)
            .WithMessage("Ngày phiếu thu/chi không hợp lệ.");

        RuleFor(x => x.SegmentScope)
            .Must(s => s is SegmentScopes.Shared or SegmentScopes.Retail or SegmentScopes.Wholesale)
            .WithMessage("Nhóm khách tính Lãi/Lỗ không hợp lệ.");
    }
}

public sealed class CashTransferValidator : AbstractValidator<CashTransferRequest>
{
    public CashTransferValidator()
    {
        RuleFor(x => x.FromAccountId)
            .GreaterThan(0).WithMessage("Vui lòng chọn ví chuyển đi.");

        RuleFor(x => x.ToAccountId)
            .GreaterThan(0).WithMessage("Vui lòng chọn ví nhận.")
            .NotEqual(x => x.FromAccountId).WithMessage("Ví nhận phải khác ví chuyển đi.");

        RuleFor(x => x.Amount)
            .Must(a => MoneyMath.RoundVnd(a) > 0m).WithMessage("Số tiền chuyển phải lớn hơn 0.")
            .LessThanOrEqualTo(ValidationLimits.MaxVnd).WithMessage("Số tiền chuyển vượt giới hạn.");

        RuleFor(x => x.TxDate)
            .Must(ValidationLimits.IsValidOptionalDate)
            .WithMessage("Ngày chuyển tiền không hợp lệ.");
    }
}
