namespace KiotLite.Web.Domain.Entities;

public class User
{
    public long Id { get; set; }
    public string Username { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string? Phone { get; set; }
    public string PasswordHash { get; set; } = string.Empty;
    public short FailedAttempts { get; set; }
    public DateTimeOffset? LockedUntil { get; set; }
    public DateTimeOffset? LastLoginAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public class StoreSetting
{
    public short Id { get; set; } = 1;
    public string StoreName { get; set; } = string.Empty;
    public string? Phone { get; set; }
    public string? Address { get; set; }
    public string? LogoObjectKey { get; set; }
    public string DefaultPrintSize { get; set; } = "A5";
    public short ApDueSoonDays { get; set; } = 2;
    public string? FooterNote { get; set; }
    public string? VietQrBankBin { get; set; }
    public string? VietQrAccountNo { get; set; }
    public string? VietQrAccountName { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public class UomTemplate
{
    public long Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public decimal DefaultFactor { get; set; } = 1m;
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public class VietQrBank
{
    public long Id { get; set; }
    public string Bin { get; set; } = string.Empty;
    public string ShortName { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public class DocumentSequence
{
    public string DocType { get; set; } = string.Empty;
    public string PrefixDate { get; set; } = string.Empty;
    public int LastSeq { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}
