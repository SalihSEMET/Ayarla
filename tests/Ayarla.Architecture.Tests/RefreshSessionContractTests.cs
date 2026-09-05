using System.ComponentModel.DataAnnotations;
using Ayarla.Application.DTOs.Auth;

namespace Ayarla.Architecture.Tests;

public sealed class RefreshSessionContractTests
{
    [Fact]
    public void Legacy_refresh_request_without_attempt_id_remains_valid()
    {
        var request = new RefreshSessionDto
        {
            RefreshToken = new string('r', 64)
        };

        Assert.Empty(Validate(request));
    }

    [Fact]
    public void Explicit_empty_refresh_attempt_id_is_rejected()
    {
        var request = new RefreshSessionDto
        {
            RefreshAttemptId = Guid.Empty,
            RefreshToken = new string('r', 64)
        };

        var error = Assert.Single(Validate(request));
        Assert.Contains(nameof(RefreshSessionDto.RefreshAttemptId), error.MemberNames);
    }

    private static IReadOnlyCollection<ValidationResult> Validate(
        RefreshSessionDto request)
    {
        var results = new List<ValidationResult>();
        Validator.TryValidateObject(
            request,
            new ValidationContext(request),
            results,
            validateAllProperties: true);
        return results;
    }
}
