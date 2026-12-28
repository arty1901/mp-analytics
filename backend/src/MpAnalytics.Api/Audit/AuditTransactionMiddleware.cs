using MpAnalytics.Infrastructure.Persistence;

namespace MpAnalytics.Api.Audit;

public sealed class AuditTransactionMiddleware(RequestDelegate next)
{
    private static readonly string[] AuditedPrefixes =
    [
        "/api/v1/auth",
        "/api/v1/settings/wb",
        "/api/v1/settings/ozon",
        "/api/v1/costs",
        "/api/v1/catalog",
        "/api/v1/alerts",
    ];

    public async Task InvokeAsync(HttpContext context)
    {
        if (!ShouldWrap(context)
            || context.RequestServices.GetService<AppDbContext>() is not { } dbContext)
        {
            await next(context);
            return;
        }

        await using var transaction = await dbContext.Database.BeginTransactionAsync(
            context.RequestAborted);
        try
        {
            await next(context);
            if (context.Response.StatusCode >= StatusCodes.Status500InternalServerError)
            {
                await transaction.RollbackAsync(CancellationToken.None);
            }
            else
            {
                await transaction.CommitAsync(CancellationToken.None);
            }
        }
        catch
        {
            await transaction.RollbackAsync(CancellationToken.None);
            throw;
        }
    }

    private static bool ShouldWrap(HttpContext context)
    {
        if (HttpMethods.IsGet(context.Request.Method)
            || HttpMethods.IsHead(context.Request.Method)
            || HttpMethods.IsOptions(context.Request.Method))
        {
            return false;
        }

        var path = context.Request.Path;
        if (path.StartsWithSegments("/api/v1/alerts/check", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return AuditedPrefixes.Any(prefix =>
            path.StartsWithSegments(prefix, StringComparison.OrdinalIgnoreCase));
    }
}
