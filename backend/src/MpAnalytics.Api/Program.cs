using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using MpAnalytics.Infrastructure.Persistence;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOpenApi();

builder.Services.AddDbContext<AppDbContext>((services, options) =>
{
    var configuration = services.GetRequiredService<IConfiguration>();
    var connectionString = configuration.GetConnectionString("Postgres")
        ?? throw new InvalidOperationException("Connection string 'Postgres' is not configured.");

    options.UseNpgsql(connectionString);
});

builder.Services.AddHealthChecks()
    .AddDbContextCheck<AppDbContext>(name: "postgres");

var app = builder.Build();

app.MapOpenApi();
app.MapGet("/health", GetHealthAsync)
    .WithName("GetHealth")
    .WithTags("System");

app.Run();

static async Task<IResult> GetHealthAsync(
    HealthCheckService healthCheckService,
    CancellationToken cancellationToken)
{
    var report = await healthCheckService.CheckHealthAsync(cancellationToken);

    var payload = new
    {
        status = report.Status.ToString(),
        checks = report.Entries.Select(entry => new
        {
            name = entry.Key,
            status = entry.Value.Status.ToString(),
        }),
    };

    return report.Status == HealthStatus.Healthy
        ? Results.Json(payload)
        : Results.Json(payload, statusCode: StatusCodes.Status503ServiceUnavailable);
}

public partial class Program;
