using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;

namespace RequestManager.Api.Middleware;

public sealed class ApiExceptionHandler(ILogger<ApiExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        if (IsDatabaseTimeout(exception))
        {
            logger.LogWarning(
                "Database command timed out while processing {Method} {Path}.",
                httpContext.Request.Method,
                httpContext.Request.Path);

            httpContext.Response.StatusCode = StatusCodes.Status504GatewayTimeout;
            await httpContext.Response.WriteAsJsonAsync(
                new ProblemDetails
                {
                    Status = StatusCodes.Status504GatewayTimeout,
                    Title = "The request timed out.",
                    Detail = "The request took too long to process. Please try again.",
                    Instance = httpContext.Request.Path
                },
                cancellationToken);

            return true;
        }

        logger.LogError(exception, "Unhandled exception while processing an API request.");

        httpContext.Response.StatusCode = StatusCodes.Status500InternalServerError;
        await httpContext.Response.WriteAsJsonAsync(
            new ProblemDetails
            {
                Status = StatusCodes.Status500InternalServerError,
                Title = "An unexpected error occurred.",
                Instance = httpContext.Request.Path
            },
            cancellationToken);

        return true;
    }

    private static bool IsDatabaseTimeout(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException!)
        {
            if (current is TimeoutException || current is SqlException { Number: -2 })
            {
                return true;
            }
        }

        return false;
    }
}
