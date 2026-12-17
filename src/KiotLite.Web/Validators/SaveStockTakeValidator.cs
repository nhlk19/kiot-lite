using FluentValidation;
using KiotLite.Web.Services;

namespace KiotLite.Web.Validators;

public sealed class SaveStockTakeValidator : AbstractValidator<SaveStockTakeRequest>
{
    public SaveStockTakeValidator()
    {
        RuleFor(x => x.ScopeType)
            .Must(s => s is StockTakeScopeTypes.All or StockTakeScopeTypes.Location or StockTakeScopeTypes.Custom)
            .WithMessage("Phạm vi kiểm kho không hợp lệ.");

        RuleFor(x => x.ScopeLocation)
            .NotEmpty()
            .When(x => x.ScopeType == StockTakeScopeTypes.Location)
            .WithMessage("Vui lòng chọn Vị trí kệ để kiểm kho.")
            .MaximumLength(100)
            .WithMessage("Tên vị trí kệ tối đa 100 ký tự.");

        RuleFor(x => x.Items)
            .Cascade(CascadeMode.Stop)
            .NotNull().WithMessage("Phiếu kiểm kho phải có ít nhất 1 sản phẩm.")
            .NotEmpty().WithMessage("Phiếu kiểm kho phải có ít nhất 1 sản phẩm.")
            .Must(items => items.Select(i => i.ProductId).Distinct().Count() == items.Count)
            .WithMessage("Không được chọn trùng cùng 1 sản phẩm trong phiếu kiểm kho.");

        RuleForEach(x => x.Items).ChildRules(item =>
        {
            item.RuleFor(i => i.ProductId).GreaterThan(0).WithMessage("Dòng kiểm thiếu sản phẩm.");
            item.RuleFor(i => i.CountedUomId).GreaterThan(0).WithMessage("Dòng kiểm thiếu đơn vị tính.");
            item.RuleFor(i => i.CountedQty)
                .GreaterThanOrEqualTo(0m).WithMessage("Số lượng đếm thực tế không được âm.")
                .LessThanOrEqualTo(ValidationLimits.MaxQty).WithMessage("Số lượng đếm thực tế vượt giới hạn.");
        });
    }
}
