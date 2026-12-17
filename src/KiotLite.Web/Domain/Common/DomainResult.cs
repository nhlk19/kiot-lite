namespace KiotLite.Web.Domain.Common;

public static class DomainErrorCodes
{
    public const string Unauthorized = "UNAUTHORIZED";
    public const string AccountLocked = "ACCOUNT_LOCKED";
    public const string InsufficientStock = "INSUFFICIENT_STOCK";
    public const string CreditLimitOrOverdue = "CREDIT_LIMIT_OR_OVERDUE";
    public const string ImmutableDocument = "IMMUTABLE_DOCUMENT";
    public const string StockBelowReserved = "STOCK_BELOW_RESERVED";
    public const string ValidationError = "VALIDATION_ERROR";
    public const string NotFound = "NOT_FOUND";
    public const string Conflict = "CONFLICT";
}

public sealed class DomainException : Exception
{
    public string Code { get; }
    public int HttpStatusCode { get; }
    public object? Details { get; }

    public DomainException(string code, string message, int httpStatusCode = 400, object? details = null)
        : base(message)
    {
        Code = code;
        HttpStatusCode = httpStatusCode;
        Details = details;
    }
}

public sealed record DomainError(string Code, string Message, object? Details = null);

public sealed class DomainResult<T>
{
    public bool Success { get; }
    public T? Data { get; }
    public DomainError? Error { get; }

    private DomainResult(bool success, T? data, DomainError? error)
    {
        Success = success;
        Data = data;
        Error = error;
    }

    public static DomainResult<T> Ok(T data) => new(true, data, null);

    public static DomainResult<T> Fail(string code, string message, object? details = null) =>
        new(false, default, new DomainError(code, message, details));
}

public static class DocTypes
{
    public const string SalesOrder = "DH";
    public const string PurchaseOrder = "PN";
    public const string SalesReturn = "TH";
    public const string PurchaseReturn = "TN";
    public const string StockTake = "KK";
    public const string DebtPayment = "CN";
    public const string CashIncome = "PT";
    public const string CashExpense = "PC";
    public const string CashTransfer = "CQ";
}
