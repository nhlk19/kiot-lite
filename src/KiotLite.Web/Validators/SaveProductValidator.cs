using FluentValidation;
using KiotLite.Web.Domain.Common;
using KiotLite.Web.Domain.Enums;
using KiotLite.Web.Services;

namespace KiotLite.Web.Validators;

public sealed class SaveProductValidator : AbstractValidator<SaveProductRequest>
{
    public SaveProductValidator()
    {
        RuleFor(x => x.Sku)
            .MaximumLength(50).WithMessage("Mã SKU không được vượt quá 50 ký tự.");

        RuleFor(x => x.Name)
            .NotEmpty().WithMessage("Vui lòng nhập Tên sản phẩm trước khi lưu!")
            .MaximumLength(255).WithMessage("Tên sản phẩm không được vượt quá 255 ký tự.");

        RuleFor(x => x.StorageLocation)
            .MaximumLength(100).WithMessage("Vị trí kệ không được vượt quá 100 ký tự.");

        RuleFor(x => x.BaseUomName)
            .NotEmpty().WithMessage("Đơn vị bán lẻ nhỏ nhất không được để trống.")
            .MaximumLength(50).WithMessage("Tên ĐVT không được vượt quá 50 ký tự.");

        RuleFor(x => x.MinStock)
            .GreaterThanOrEqualTo(0m).WithMessage("Mức cảnh báo sắp hết không được âm.")
            .LessThanOrEqualTo(ValidationLimits.MaxQty).WithMessage("Mức cảnh báo vượt quá giới hạn cho phép.");

        RuleFor(x => x.MaxStock)
            .Must((req, max) => !max.HasValue || (max.Value >= req.MinStock && max.Value <= ValidationLimits.MaxQty))
            .WithMessage("Mức tồn tối đa phải lớn hơn hoặc bằng mức tối thiểu và nằm trong giới hạn cho phép.");

        RuleFor(x => x.Uoms)
            .Cascade(CascadeMode.Stop)
            .NotNull().WithMessage("Sản phẩm phải có ít nhất 1 đơn vị tính.")
            .NotEmpty().WithMessage("Sản phẩm phải có ít nhất 1 đơn vị tính.")
            .Must(u => u.Count(x => x.IsBase) == 1)
            .WithMessage("Sản phẩm phải có đúng 1 đơn vị tính cơ sở.")
            .Must(u => u.Count(x => x.IsDefaultPurchase) <= 1)
            .WithMessage("Chỉ được chọn tối đa 1 đơn vị nhập mặc định.")
            .Must((req, u) =>
            {
                var baseName = req.BaseUomName?.Trim() ?? string.Empty;
                return u.Select(x => (x.IsBase ? baseName : x.UomName.Trim()).ToLowerInvariant()).Distinct().Count() == u.Count;
            })
            .WithMessage("Tên các đơn vị tính trên cùng sản phẩm không được trùng nhau.");

        RuleForEach(x => x.Uoms).ChildRules(uom =>
        {
            uom.RuleFor(u => u.UomName)
                .NotEmpty().WithMessage("Tên đơn vị tính không được để trống.")
                .MaximumLength(50).WithMessage("Tên đơn vị tính không được vượt quá 50 ký tự.");

            uom.RuleFor(u => u.Barcode)
                .MaximumLength(100).WithMessage("Mã vạch không được vượt quá 100 ký tự.");

            uom.RuleFor(u => u.Factor)
                .Must(f => MoneyMath.RoundQty(f) > 0m).WithMessage("Hệ số quy đổi phải lớn hơn 0.")
                .LessThanOrEqualTo(ValidationLimits.MaxQty).WithMessage("Hệ số quy đổi vượt giới hạn cho phép.")
                .Must((u, factor) => !u.IsBase || factor == 1m)
                .WithMessage("Đơn vị tính cơ sở phải có hệ số quy đổi bằng 1.");
        });

        RuleForEach(x => x.Tiers).ChildRules(tier =>
        {
            tier.RuleFor(t => t.UomName)
                .NotEmpty().WithMessage("Bậc thang thiếu đơn vị tính áp dụng.")
                .MaximumLength(50);

            tier.RuleFor(t => t.TierName)
                .MaximumLength(120).WithMessage("Tên mức giá bậc thang tối đa 120 ký tự.");

            tier.RuleFor(t => t.MinQty)
                .Must(q => MoneyMath.RoundQty(q) > 0m).WithMessage("Mốc số lượng bậc thang phải lớn hơn 0.")
                .LessThanOrEqualTo(ValidationLimits.MaxQty).WithMessage("Mốc số lượng bậc thang vượt giới hạn.");

            tier.RuleFor(t => t.DiscountType)
                .Must(dt => dt is TierDiscountTypes.FixedPrice or TierDiscountTypes.PercentOff)
                .WithMessage("Loại áp giá bậc thang không hợp lệ.");

            tier.RuleFor(t => t.DiscountValue)
                .GreaterThanOrEqualTo(0m).WithMessage("Giá trị bậc thang không được âm.")
                .LessThanOrEqualTo(ValidationLimits.MaxVnd).WithMessage("Giá trị bậc thang vượt giới hạn.")
                .Must((t, v) => t.DiscountType != TierDiscountTypes.PercentOff || v <= 100m)
                .WithMessage("Phần trăm giảm giá bậc thang tối đa là 100%.");
        });
    }
}
