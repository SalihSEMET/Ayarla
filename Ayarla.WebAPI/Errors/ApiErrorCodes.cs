namespace Ayarla.WebAPI.Errors;

public static class ApiErrorCodes
{
    public const string InvalidRequest = "invalid_request";
    public const string ValidationError = "validation_error";
    public const string AuthenticationRequired = "authentication_required";
    public const string AuthenticationFailed = "authentication_failed";
    public const string Forbidden = "forbidden";
    public const string EndpointNotFound = "endpoint_not_found";
    public const string ResourceNotFound = "resource_not_found";
    public const string Conflict = "conflict";
    public const string ConcurrencyConflict = "concurrency_conflict";
    public const string RateLimitExceeded = "rate_limit_exceeded";
    public const string DependencyUnavailable = "dependency_unavailable";
    public const string InternalError = "internal_error";
}
