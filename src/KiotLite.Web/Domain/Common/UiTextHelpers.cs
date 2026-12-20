using KiotLite.Web.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace KiotLite.Web.Domain.Common;

/// <summary>
/// Centralizes plain-Vietnamese labels for internal enum/status codes and safe user-facing error messages.
/// </summary>
public static class UiTextHelpers
{
    public static string FriendlyError(Exception ex, string fallback) => ex switch
    {
        DomainException dex => dex.Message,
        DbUpdateException dbEx => DbExceptionMapper.Map(dbEx, fallback).Message,
        _ => fallback
    };

    public static string AccountTypeLabel(string? accountType) => accountType switch
    {
        FundAccountTypes.Cash => "Tiền mặt",
        FundAccountTypes.BusinessBank => "Ngân hàng",
        FundAccountTypes.EWallet => "Ví điện tử",
        _ => accountType ?? "—"
    };

    public static string CashTxTypeLabel(string? txType) => txType switch
    {
        CashTxTypes.Income => "Thu",
        CashTxTypes.Expense => "Chi",
        CashTxTypes.TransferIn => "Chuyển vào",
        CashTxTypes.TransferOut => "Chuyển ra",
        _ => txType ?? "—"
    };

    public static string CashSourceTypeLabel(string? sourceType) => sourceType switch
    {
        CashSourceTypes.Manual => "Ghi tay",
        CashSourceTypes.AutoSales => "Bán hàng",
        CashSourceTypes.AutoPurchase => "Nhập hàng",
        CashSourceTypes.AutoDebt => "Thu/Trả nợ",
        CashSourceTypes.AutoReturn => "Trả hàng",
        CashSourceTypes.AutoTransfer => "Chuyển quỹ",
        CashSourceTypes.Reversal => "Phiếu bù hủy",
        _ => sourceType ?? "—"
    };

    public static string SegmentScopeLabel(string? scope) => scope switch
    {
        SegmentScopes.Shared => "Dùng chung",
        SegmentScopes.Retail => "Khách lẻ",
        SegmentScopes.Wholesale => "Khách buôn",
        _ => scope ?? "—"
    };

    public static string DocumentStatusLabel(string? status) => status switch
    {
        DocumentStatuses.Draft => "Nháp",
        DocumentStatuses.Confirmed => "Đang giữ hàng",
        DocumentStatuses.Completed => "Hoàn thành",
        DocumentStatuses.Cancelled => "Đã hủy",
        DocumentStatuses.Balanced => "Đã chốt",
        _ => status ?? "—"
    };

    public static string DebtModeLabel(string? mode) => mode switch
    {
        "FIFO" => "Tự động từ đơn cũ",
        "MANUAL" => "Tự chọn đơn",
        _ => mode ?? "—"
    };

    public static string ReturnRefundModeLabel(string? mode) => mode switch
    {
        SalesReturnRefundModes.OffsetAr => "Trừ vào nợ",
        SalesReturnRefundModes.CustomerCredit => "Giữ trừ đơn sau",
        SalesReturnRefundModes.Refund => "Hoàn tiền",
        _ => mode ?? "—"
    };
}
