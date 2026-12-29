using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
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
using MpAnalytics.Api.Workspaces;
using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Ai;
using MpAnalytics.Core.Alerts;
using MpAnalytics.Core.Auth;
using MpAnalytics.Core.Metrics;
using MpAnalytics.Core.Ozon;
using MpAnalytics.Core.Reports;
using MpAnalytics.Core.Storage;
using MpAnalytics.Core.Sync;
using MpAnalytics.Core.Wb;
using MpAnalytics.Infrastructure.Integrations;
using MpAnalytics.Infrastructure.Persistence;
using MpAnalytics.Infrastructure.Reports;
using MpAnalytics.Infrastructure.Storage;
using MpAnalytics.Infrastructure.Telegram;
using MpAnalytics.Jobs.Sync;

var builder = WebApplication.CreateBuilder(args);
var isDevelopment = builder.Environment.IsDevelopment();
var isProduction = !isDevelopment;

builder.Logging.ClearProviders();
builder.Logging.AddJsonConsole(options => options.IncludeScopes = true);

var configuredBodyLimit = builder.Configuration
    .GetSection(RateLimitingOptions.SectionName)
    .Get<RateLimitingOptions>();
builder.WebHost.ConfigureKestrel(options =>
    options.Limits.MaxRequestBodySize =
        configuredBodyLimit?.MaxRequestBodyBytes ?? new RateLimitingOptions().MaxRequestBodyBytes);

builder.Services.AddOpenApi();
builder.Services.AddProblemDetails();
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.ForwardLimit = 1;
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
});
builder.Services.AddApiRateLimiting();
builder.Services.AddWorkspaces(builder.Configuration);
builder.Services.AddAppAuth(builder.Configuration, isDevelopment);
builder.Services.AddScoped<AuditLogger>();
builder.Services.AddSingleton<HealthCheckCache>();
builder.Services.AddIntegrations(builder.Configuration, isProduction);
builder.Services.AddStorage(builder.Configuration, isProduction);
builder.Services.AddReporting(builder.Configuration);
builder.Services.AddAi(builder.Configuration, isProduction);
builder.Services.AddTelegramBot();
builder.Services.AddSingleton<SyncRunDispatcher>();
builder.Services.AddHostedService<SyncBackgroundWorker>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<SyncRunDispatcher>());
builder.Services.AddSingleton<ReportJobDispatcher>();
builder.Services.AddSingleton<IReportJobEnqueuer>(sp => sp.GetRequiredService<ReportJobDispatcher>());
builder.Services.AddHostedService<ReportBackgroundWorker>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<ReportJobDispatcher>());
builder.Services.AddSingleton<TelegramUpdateDispatcher>();
builder.Services.AddSingleton<TelegramUpdateDeduplicator>();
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

ValidateConfiguration(app.Services);

if (isDevelopment)
{
    await app.InitializeDevelopmentDataAsync();
}

await app.RecoverAbandonedWorkAsync();

var rateLimitingOptions = app.Services.GetRequiredService<IOptions<RateLimitingOptions>>().Value;
rateLimitingOptions.Validate();
app.UseForwardedHeaders();
app.UseExceptionHandler();
if (isProduction)
{
    app.UseHsts();
}

app.UseMiddleware<RequestContextMiddleware>();
app.UseApiRequestSizeLimit(rateLimitingOptions);
app.UseRouting();
app.UseAuthentication();
app.UseRateLimiter();
app.UseMiddleware<WorkspaceContextMiddleware>();
app.UseAuthorization();
app.UseMiddleware<AuditTransactionMiddleware>();

if (isDevelopment)
{
    app.MapOpenApi();
}

app.MapGet("/health", GetHealthAsync)
    .WithName("GetHealth")
    .WithTags("System");

var api = app.MapGroup("/api/v1");
api.MapAuthEndpoints(isDevelopment);
api.MapWorkspaceEndpoints();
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
    HealthCheckCache healthCheckCache,
    CancellationToken cancellationToken)
{
    var snapshot = await healthCheckCache.GetAsync(cancellationToken);

    var payload = new
    {
        status = snapshot.Status.ToString(),
        checks = snapshot.Checks.Select(check => new
        {
            name = check.Name,
            status = check.Status.ToString(),
        }),
    };

    return snapshot.Status == Microsoft.Extensions.Diagnostics.HealthChecks.HealthStatus.Healthy
        ? Results.Json(payload)
        : Results.Json(payload, statusCode: StatusCodes.Status503ServiceUnavailable);
}

static void ValidateConfiguration(IServiceProvider services)
{
    _ = services.GetRequiredService<IOptions<TelegramOptions>>().Value;
    _ = services.GetRequiredService<IOptions<JwtOptions>>().Value;
    _ = services.GetRequiredService<IOptions<DevOptions>>().Value;
    _ = services.GetRequiredService<IOptions<SecurityOptions>>().Value;
    _ = services.GetRequiredService<IOptions<SyncOptions>>().Value;
    _ = services.GetRequiredService<IOptions<AlertsOptions>>().Value;
    _ = services.GetRequiredService<IOptions<AssortmentOptions>>().Value;
    _ = services.GetRequiredService<IOptions<WbOptions>>().Value;
    _ = services.GetRequiredService<IOptions<OzonOptions>>().Value;
    _ = services.GetRequiredService<IOptions<StorageOptions>>().Value;
    _ = services.GetRequiredService<IOptions<AiOptions>>().Value;
    _ = services.GetRequiredService<IOptions<ReportOptions>>().Value;
    _ = services.GetRequiredService<IOptions<RateLimitingOptions>>().Value;
}

public partial class Program;
