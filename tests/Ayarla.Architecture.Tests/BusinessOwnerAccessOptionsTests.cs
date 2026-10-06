using Ayarla.Infrastructure.Authentication;

namespace Ayarla.Architecture.Tests;

public sealed class BusinessOwnerAccessOptionsTests
{
    [Fact]
    public void Owner_assurance_is_required_by_default() =>
        Assert.True(new BusinessOwnerAccessOptions().RequireVerifiedAccount);

    [Theory]
    [InlineData(true, false, true)]
    [InlineData(false, true, true)]
    [InlineData(true, true, true)]
    [InlineData(false, false, false)]
    public void Default_assurance_preserves_privileged_roles(bool owner, bool admin, bool expected) =>
        Assert.Equal(expected, new BusinessOwnerAccessOptions().RequiresAssurance(owner, admin));

    [Fact]
    public void Relaxation_is_development_only_and_admin_assurance_is_never_relaxed()
    {
        var options = new BusinessOwnerAccessOptions { RequireVerifiedAccount = false };
        options.Validate(isDevelopment: true);
        Assert.Throws<InvalidOperationException>(() => options.Validate(isDevelopment: false));
        Assert.False(options.RequiresAssurance(isBusinessOwner: true, isSuperAdmin: false));
        Assert.True(options.RequiresAssurance(isBusinessOwner: true, isSuperAdmin: true));
    }
}
