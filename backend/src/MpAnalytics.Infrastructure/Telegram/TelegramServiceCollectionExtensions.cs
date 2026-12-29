using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MpAnalytics.Core.Bot;
using MpAnalytics.Core.Reports;
using MpAnalytics.Core.Storage;

namespace MpAnalytics.Infrastructure.Telegram;

public static class TelegramServiceCollectionExtensions
{
    public static IServiceCollection AddTelegramBot(this IServiceCollection services)
    {
        services.AddSingleton<ITelegramMessenger, TelegramBotMessenger>();
        services.AddSingleton<TelegramWorkspaceSelectionStore>();
        services.AddScoped<TelegramBotService>();
        services.AddScoped(sp => new ReportDeliveryService(
            sp.GetRequiredService<IReportJobRepository>(),
            sp.GetRequiredService<IFileStorage>(),
            sp.GetRequiredService<ITelegramMessenger>(),
            sp.GetRequiredService<IOptions<ReportOptions>>().Value,
            sp.GetRequiredService<TimeProvider>()));

        return services;
    }
}
