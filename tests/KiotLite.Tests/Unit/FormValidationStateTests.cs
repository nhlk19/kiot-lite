using KiotLite.Web.Domain.Common;

namespace KiotLite.Tests.Unit;

public sealed class FormValidationStateTests
{
    [Fact]
    public void Set_TracksInsertionOrderAndFirstError()
    {
        var state = new FormValidationState();
        Assert.False(state.HasErrors);
        Assert.Null(state.FirstErrorKey);
        Assert.Null(state.FirstErrorMessage);

        state.Set("pf-sku", "Mã hàng không hợp lệ.");
        state.Set("pf-name", "Vui lòng nhập tên sản phẩm.");

        Assert.True(state.HasErrors);
        Assert.Equal("pf-sku", state.FirstErrorKey);
        Assert.Equal("Mã hàng không hợp lệ.", state.FirstErrorMessage);
        Assert.True(state.Has("pf-sku"));
        Assert.True(state.Has("pf-name"));
        Assert.False(state.Has("pf-min"));
        Assert.Equal("Vui lòng nhập tên sản phẩm.", state.Get("pf-name"));
        Assert.Null(state.Get("missing"));
    }

    [Fact]
    public void ClassHelpers_AppendInvalidAndErrorClassesOnlyWhenPresent()
    {
        var state = new FormValidationState();
        Assert.Equal("input", state.InputClass("pf-name"));
        Assert.Equal("select", state.InputClass("pf-cat", "select"));
        Assert.Equal("form-group", state.GroupClass("pf-name"));

        state.Set("pf-name", "Bắt buộc");
        Assert.Equal("input is-invalid", state.InputClass("pf-name"));
        Assert.Equal("select is-invalid", state.InputClass("pf-name", "select"));
        Assert.Equal("form-group has-error", state.GroupClass("pf-name"));
        Assert.Equal("form-group mb-3 has-error", state.GroupClass("pf-name", "form-group mb-3"));
    }

    [Fact]
    public void ClearAndPrefixAndHasAny_BehavePredictably()
    {
        var state = new FormValidationState();
        state.Set("pf-sku", "Lỗi SKU");
        state.Set("pf-uom-name-0", "Lỗi tên ĐVT 0");
        state.Set("pf-uom-factor-0", "Lỗi quy đổi 0");
        state.Set("pf-tier-min-1", "Lỗi SL bậc thang");

        Assert.True(state.HasAny("pf-name", "pf-sku"));
        Assert.False(state.HasAny("pf-name", "pf-min"));
        Assert.True(state.HasPrefix("pf-uom-"));
        Assert.False(state.HasPrefix("pf-other-"));

        Assert.True(state.Clear("pf-sku"));
        Assert.False(state.Clear("pf-sku"));
        Assert.Equal("pf-uom-name-0", state.FirstErrorKey);

        state.ClearPrefix("pf-uom-");
        Assert.False(state.HasPrefix("pf-uom-"));
        Assert.True(state.Has("pf-tier-min-1"));

        state.Clear();
        Assert.False(state.HasErrors);
        Assert.Null(state.FirstErrorKey);
    }

    [Fact]
    public void Set_IgnoresBlankKeyOrBlankMessage()
    {
        var state = new FormValidationState();
        state.Set("", "Msg");
        state.Set("pf-name", "   ");
        Assert.False(state.HasErrors);
    }
}
