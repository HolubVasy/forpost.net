namespace ForPost.Security;

/// <summary>
/// REST auth: the X-API-Key header, answered in the original's {"detail": ...}
/// shape.
/// </summary>
public sealed class ApiKeyFilter(ApiKeyValidator keys) : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(
        EndpointFilterInvocationContext context,
        EndpointFilterDelegate next
    )
    {
        var provided = context
            .HttpContext.Request.Headers[ApiKeyValidator.HeaderName]
            .FirstOrDefault();
        if (provided is null)
            return Unauthorized("Missing API key");
        if (!keys.IsValid(provided))
            return Unauthorized("Invalid API key");
        return await next(context);
    }

    private static IResult Unauthorized(string detail) =>
        Results.Json(
            new { detail },
            statusCode: StatusCodes.Status401Unauthorized
        );
}

/// <summary>
/// Rate limit for actions. Queries and safety actions (read, status, kill) stay
/// exempt.
/// </summary>
public sealed class RateLimitFilter(RateLimiter limiter) : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(
        EndpointFilterInvocationContext context,
        EndpointFilterDelegate next
    ) =>
        limiter.TryAcquire()
            ? await next(context)
            : Results.Json(
                new { detail = "Rate limit exceeded" },
                statusCode: StatusCodes.Status429TooManyRequests
            );
}
