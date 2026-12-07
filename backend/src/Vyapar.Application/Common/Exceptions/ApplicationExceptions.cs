namespace Vyapar.Application.Common.Exceptions;

/// <summary>The resource does not exist or is not visible to the current tenant (HTTP 404).</summary>
public sealed class ResourceNotFoundException(string message) : Exception(message);

/// <summary>The caller is authenticated but lacks the required permission (HTTP 403).</summary>
public sealed class PermissionDeniedException(string message) : Exception(message);

/// <summary>
/// The request conflicts with the current state of the resource (HTTP 409). <see cref="Code"/> and
/// <see cref="Details"/> are returned as problem-details extensions so clients can react programmatically.
/// </summary>
public sealed class BusinessRuleViolationException(string message, string? code = null, object? details = null) : Exception(message)
{
    public string? Code { get; } = code;
    public object? Details { get; } = details;
}

/// <summary>One or more request fields are invalid (HTTP 400 with field errors).</summary>
public sealed class RequestValidationException(IReadOnlyDictionary<string, string[]> errors)
    : Exception("One or more validation errors occurred.")
{
    public IReadOnlyDictionary<string, string[]> Errors { get; } = errors;

    public RequestValidationException(string field, string error)
        : this(new Dictionary<string, string[]> { [field] = [error] })
    {
    }
}
