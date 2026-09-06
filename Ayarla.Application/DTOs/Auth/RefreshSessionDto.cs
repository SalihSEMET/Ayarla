using System.ComponentModel.DataAnnotations;

namespace Ayarla.Application.DTOs.Auth;

public sealed class RefreshSessionDto : IValidatableObject
{
    [Required]
    [StringLength(512, MinimumLength = 32)]
    public string RefreshToken { get; set; } = string.Empty;

    // Optional for rolling upgrades. Current clients always send this value so
    // retries can replay the same rotation safely; legacy clients retain the
    // pre-idempotency, single-attempt behavior.
    public Guid? RefreshAttemptId { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (RefreshAttemptId == Guid.Empty)
        {
            yield return new ValidationResult(
                "Refresh attempt ID is required.",
                [nameof(RefreshAttemptId)]);
        }
    }
}
