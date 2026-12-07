using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Vyapar.Application.Common.Exceptions;

namespace Vyapar.Api.Middleware;

public sealed partial class GlobalExceptionHandler(
    ILogger<GlobalExceptionHandler> logger,
    IProblemDetailsService problemDetailsService) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        var (status, title, detail) = exception switch
        {
            RequestValidationException => (StatusCodes.Status400BadRequest, "Validation failed", exception.Message),
            ResourceNotFoundException => (StatusCodes.Status404NotFound, "Not found", exception.Message),
            PermissionDeniedException => (StatusCodes.Status403Forbidden, "Forbidden", exception.Message),
            BusinessRuleViolationException => (StatusCodes.Status409Conflict, "Request conflicts with current state", exception.Message),
            UnauthorizedAccessException => (StatusCodes.Status401Unauthorized, "Request rejected", "The request could not be completed."),
            InvalidOperationException => (StatusCodes.Status400BadRequest, "Request rejected", "The request could not be completed."),
            _ => (StatusCodes.Status500InternalServerError, "An unexpected error occurred", "The request could not be completed."),
        };

        if (status == StatusCodes.Status500InternalServerError)
        {
            UnhandledRequestException(logger, exception, httpContext.Request.Path);
        }
        else
        {
            RejectedRequest(logger, status, exception.GetType().Name, httpContext.Request.Path);
        }

        ProblemDetails problem = exception is RequestValidationException validation
            ? new ValidationProblemDetails(validation.Errors.ToDictionary(x => x.Key, x => x.Value))
            : new ProblemDetails();
        problem.Status = status;
        problem.Title = title;
        problem.Detail = detail;
        problem.Instance = httpContext.Request.Path;
        if (exception is BusinessRuleViolationException { Code: not null } conflict)
        {
            problem.Extensions["code"] = conflict.Code;
            if (conflict.Details is not null)
            {
                problem.Extensions["details"] = conflict.Details;
            }
        }

        httpContext.Response.StatusCode = status;
        return await problemDetailsService.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = problem,
        });
    }

    [LoggerMessage(
        EventId = 1000,
        Level = LogLevel.Error,
        Message = "Unhandled exception while processing {RequestPath}")]
    private static partial void UnhandledRequestException(
        ILogger logger,
        Exception exception,
        string requestPath);

    [LoggerMessage(
        EventId = 1001,
        Level = LogLevel.Warning,
        Message = "Request to {RequestPath} rejected with {StatusCode} ({ExceptionType})")]
    private static partial void RejectedRequest(
        ILogger logger,
        int statusCode,
        string exceptionType,
        string requestPath);
}
