namespace KiotLite.Web.Domain.Enums;

/// <summary>
/// String constants matching PostgreSQL CHECK constraints in 002_core_tables.sql.
/// Stored directly as VARCHAR to avoid Npgsql enum registration friction across DbUp scripts.
/// </summary>
public static class PrintSizes
{
    public const string A4 = "A4";
    public const string A5 = "A5";
    public const string K80 = "K80";
}

public static class DiscountTypes
{
    public const string Amount = "AMOUNT";
    public const string Percent = "PERCENT";
}

public static class TierDiscountTypes
{
    public const string FixedPrice = "FIXED_PRICE";
    public const string PercentOff = "PERCENT_OFF";
}

public static class FundAccountTypes
{
    public const string Cash = "CASH";
    public const string BusinessBank = "BUSINESS_BANK";
    public const string EWallet = "E_WALLET";
}

public static class SegmentScopes
{
    public const string Shared = "SHARED";
    public const string Retail = "RETAIL";
    public const string Wholesale = "WHOLESALE";
}

public static class CashTxTypes
{
    public const string Income = "INCOME";
    public const string Expense = "EXPENSE";
    public const string TransferIn = "TRANSFER_IN";
    public const string TransferOut = "TRANSFER_OUT";
}

public static class CashSourceTypes
{
    public const string Manual = "MANUAL";
    public const string AutoSales = "AUTO_SALES";
    public const string AutoPurchase = "AUTO_PURCHASE";
    public const string AutoDebt = "AUTO_DEBT";
    public const string AutoReturn = "AUTO_RETURN";
    public const string AutoTransfer = "AUTO_TRANSFER";
    public const string Reversal = "REVERSAL";
}

public static class DocumentStatuses
{
    public const string Draft = "DRAFT";
    public const string Confirmed = "CONFIRMED";
    public const string Completed = "COMPLETED";
    public const string Cancelled = "CANCELLED";
    public const string Balanced = "BALANCED";
}

public static class PaymentStatuses
{
    public const string Unpaid = "UNPAID";
    public const string Partial = "PARTIAL";
    public const string Paid = "PAID";
}

public static class PriceRuleTypes
{
    public const string RetailBase = "RETAIL_BASE";
    public const string GroupFixed = "GROUP_FIXED";
    public const string TieredQty = "TIERED_QTY";
    public const string CustomerCustom = "CUSTOMER_CUSTOM";
    public const string CustomerFixedPct = "CUSTOMER_FIXED_PCT";
    public const string ManualOverride = "MANUAL_OVERRIDE";
}

public static class PurchaseAllocationMethods
{
    public const string ByValue = "BY_VALUE";
    public const string ByQuantity = "BY_QUANTITY";
}

public static class PurchaseCostPaidTo
{
    public const string Carrier = "CARRIER";
    public const string Supplier = "SUPPLIER";
}

public static class SalesReturnRefundModes
{
    public const string OffsetAr = "OFFSET_AR";
    public const string CustomerCredit = "CUSTOMER_CREDIT";
    public const string Refund = "REFUND";
}

public static class PurchaseReturnSettlementModes
{
    public const string OffsetAp = "OFFSET_AP";
    public const string CashRefund = "CASH_REFUND";
}

public static class PaymentPhases
{
    public const string Deposit = "DEPOSIT";
    public const string Checkout = "CHECKOUT";
    public const string Refund = "REFUND";
}

public static class InventoryChangeTypes
{
    public const string PurchaseIn = "PURCHASE_IN";
    public const string PurchaseReturnOut = "PURCHASE_RETURN_OUT";
    public const string SalesOut = "SALES_OUT";
    public const string ReturnIn = "RETURN_IN";
    public const string AdjustIn = "ADJUST_IN";
    public const string AdjustOut = "ADJUST_OUT";
}
