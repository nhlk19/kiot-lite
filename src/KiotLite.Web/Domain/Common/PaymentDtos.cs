namespace KiotLite.Web.Domain.Common;

public sealed record WalletPaymentInput(
    long FundAccountId,
    decimal Amount,
    decimal? CashTendered = null);
