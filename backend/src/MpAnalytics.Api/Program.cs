using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using MpAnalytics.Ai;
using MpAnalytics.Api.Ai;
using MpAnalytics.Api.Alerts;
using MpAnalytics.Api.Audit;
using MpAnalytics.Api.Auth;
using MpAnalytics.Api.Bot;
using MpAnalytics.Api.Catalog;
using MpAnalytics.Api.Costs;
using MpAnalytics.Api.Dashboard;
using MpAnalytics.Api.Metrics;
using MpAnalytics.Api.Ozon;
using MpAnalytics.Api.Reports;
using MpAnalytics.Api.Startup;
using MpAnalytics.Api.Sync;
using MpAnalytics.Api.Wb;
using MpAnalytics.Core.Reports;
using MpAnalytics.Infrastructure.Integrations;
using MpAnalytics.Infrastructure.Persistence;
using MpAnalytics.Infrastructure.Reports;
using MpAnalytics.Infrastructure.Storage;
using MpAnalytics.Infrastructure.Telegram;
using MpAnalytics.Jobs.Sync;

var builder = WebApplication.CreateBuilder(args);

builder.Logging.ClearProviders();
builder.Logging.AddJsonConsole(options => options.IncludeScopes = true);

var configuredBodyLimit = builder.Configuration
    .GetSection(RateLimitingOptions.SectionName)
    .Get<RateLimitingOptions>();
builder.WebHost.ConfigureKestrel(options =>
    options.Limits.MaxRequestBodySize =
        configuredBodyLimit?.MaxRequestBodyBytes ?? new RateLimitingOptions().MaxRequestBodyBytes);

builder.Services.AddOpenApi();
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.ForwardLimit = 1;
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
});
builder.Services.AddApiRateLimiting();
builder.Services.AddAppAuth(builder.Configuration, builder.Environment.IsDevelopment());
builder.Services.AddScoped<AuditLogger>();
builder.Services.AddIntegrations(builder.Configuration, builder.Environment.IsProduction());
builder.Services.AddStorage(builder.Configuration, builder.Environment.IsProduction());
builder.Services.AddReporting(builder.Configuration);
builder.Services.AddAi(builder.Configuration, builder.Environment.IsProduction());
builder.Services.AddTelegramBot();
builder.Services.AddSingleton<SyncRunDispatcher>();
builder.Services.AddHostedService<SyncBackgroundWorker>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<SyncRunDispatcher>());
builder.Services.AddSingleton<ReportJobDispatcher>();
builder.Services.AddSingleton<IReportJobEnqueuer>(sp => sp.GetRequiredService<ReportJobDispatcher>());
builder.Services.AddHostedService<ReportBackgroundWorker>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<ReportJobDispatcher>());
builder.Services.AddSingleton<TelegramUpdateDispatcher>();
builder.Services.AddHostedService<TelegramUpdateWorker>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<TelegramUpdateDispatcher>());
builder.Services.AddSyncJobs(builder.Configuration);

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

if (StartupCommand.TryParse(args, out var startupCommand))
{
    await StartupCommand.ExecuteAsync(app.Services, startupCommand, CancellationToken.None);
    return;
}

if (app.Environment.IsDevelopment())
{
    await app.InitializeDevelopmentDataAsync();
}

await app.RecoverAbandonedWorkAsync();

var rateLimitingOptions = app.Services.GetRequiredService<IOptions<RateLimitingOptions>>().Value;
rateLimitingOptions.Validate();
app.UseForwardedHeaders();
app.UseMiddleware<RequestContextMiddleware>();
app.UseApiRequestSizeLimit(rateLimitingOptions);
app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();

if (!app.Environment.IsProduction())
{
    app.MapOpenApi();
}

app.MapGet("/health", GetHealthAsync)
    .WithName("GetHealth")
    .WithTags("System");

var api = app.MapGroup("/api/v1");
api.MapAuthEndpoints(app.Environment.IsDevelopment());
api.MapAuditEndpoints();
api.MapMeEndpoints();
api.MapWbSettingsEndpoints();
api.MapOzonSettingsEndpoints();
api.MapSyncEndpoints();
api.MapCatalogEndpoints();
api.MapCostEndpoints();
api.MapDashboardEndpoints();
api.MapAlertEndpoints();
api.MapMetricsEndpoints();
api.MapReportEndpoints();
api.MapAiEndpoints();
app.MapTelegramWebhook();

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
