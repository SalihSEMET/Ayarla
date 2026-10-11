namespace Ayarla.Infrastructure.Authentication;

public sealed class BusinessOwnerAccessOptions
{
    public const string SectionName = "BusinessOwnerAccess";

    public bool RequireVerifiedAccount { get; set; } = true;
    // Only set by the host AFTER separate-database demo validation.
    public bool IsIsolatedPortfolioDemo { get; set; }

    public bool RequiresAssurance(bool isBusinessOwner, bool isSuperAdmin) =>
        !IsIsolatedPortfolioDemo && (isSuperAdmin || (isBusinessOwner && RequireVerifiedAccount));

    public void Validate(bool isDevelopment)
    {
        if (!isDevelopment && !IsIsolatedPortfolioDemo && !RequireVerifiedAccount)
            throw new InvalidOperationException(
                "Business owner account assurance can only be disabled in Development.");
    }
}
