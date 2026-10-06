namespace Ayarla.Infrastructure.Authentication;

public sealed class BusinessOwnerAccessOptions
{
    public const string SectionName = "BusinessOwnerAccess";

    public bool RequireVerifiedAccount { get; set; } = true;

    public bool RequiresAssurance(bool isBusinessOwner, bool isSuperAdmin) =>
        isSuperAdmin || (isBusinessOwner && RequireVerifiedAccount);

    public void Validate(bool isDevelopment)
    {
        if (!isDevelopment && !RequireVerifiedAccount)
            throw new InvalidOperationException(
                "Business owner account assurance can only be disabled in Development.");
    }
}
