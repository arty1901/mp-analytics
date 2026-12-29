using MpAnalytics.Core.Bot;
using MpAnalytics.Core.Reports;
using MpAnalytics.UnitTests.Reports;

namespace MpAnalytics.UnitTests.Bot;

public sealed class ReportDeliveryServiceTests
{
    private static readonly Guid WorkspaceId = Guid.Parse("018f6b8e-2f5b-7c34-9c2e-2d3c4b5a6978");
    private const long ChatId = 777L;
    private const string ObjectKey = "reports/2026/12/report.xlsx";
    private const string FileName = "report-summary-2026-12-01_2026-12-07.xlsx";

    private static readonly DateTimeOffset Now = new(2026, 12, 27, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly From = new(2026, 12, 1);
    private static readonly DateOnly To = new(2026, 12, 7);

    [Fact]
    public async Task DeliverAsync_SmallFile_SendsDocumentAndRecordsDelivery()
    {
        var context = new DeliveryContext();
        var job = CreateSucceededJob();
        context.Repository.Jobs.Add(job);
        var content = new byte[] { 1, 2, 3, 4 };

        var outcome = await context.Service.DeliverAsync(job, content, CancellationToken.None);

        Assert.Equal(ReportDeliveryOutcome.DeliveredFile, outcome);
        var document = Assert.Single(context.Messenger.Documents);
        Assert.Equal(ChatId, document.ChatId);
        Assert.Equal(FileName, document.FileName);
        Assert.Equal(content, document.Content);
        Assert.Equal("Отчёт за 01.12.2026 – 07.12.2026", document.Caption);
        Assert.Empty(context.Messenger.Messages);
        Assert.Empty(context.Storage.PresignedRequests);
        Assert.Equal(Now, job.DeliveredAt);
        Assert.Null(job.DeliveryError);
        Assert.Equal(1, context.Repository.SaveChangesCalls);
    }

    [Fact]
    public async Task DeliverAsync_DocumentFails_FallsBackToPresignedLink()
    {
        var context = new DeliveryContext();
        var job = CreateSucceededJob();
        context.Repository.Jobs.Add(job);
        context.Messenger.DocumentException = new TelegramApiException("Telegram API request failed.", 500);

        var outcome = await context.Service.DeliverAsync(job, new byte[] { 1, 2 }, CancellationToken.None);

        Assert.Equal(ReportDeliveryOutcome.DeliveredLink, outcome);
        Assert.Empty(context.Messenger.Documents);
        var message = Assert.Single(context.Messenger.Messages);
        Assert.Equal(ChatId, message.ChatId);
        Assert.Contains("Отчёт за 01.12.2026 – 07.12.2026: ", message.Text);
        Assert.Contains($"https://storage.test/{ObjectKey}?ttl=300", message.Text);
        var presigned = Assert.Single(context.Storage.PresignedRequests);
        Assert.Equal(ObjectKey, presigned.Key);
        Assert.Equal(TimeSpan.FromMinutes(5), presigned.Ttl);
        Assert.Equal(Now, job.DeliveredAt);
        Assert.Null(job.DeliveryError);
        Assert.Equal(1, context.Repository.SaveChangesCalls);
    }

    [Fact]
    public async Task DeliverAsync_AlreadyDelivered_ReturnsSkippedWithoutSendingAgain()
    {
        var context = new DeliveryContext();
        var job = CreateSucceededJob();
        job.RecordDelivery(Now);
        context.Repository.Jobs.Add(job);

        var outcome = await context.Service.DeliverAsync(job, new byte[] { 1 }, CancellationToken.None);

        Assert.Equal(ReportDeliveryOutcome.Skipped, outcome);
        Assert.Empty(context.Messenger.Documents);
        Assert.Empty(context.Messenger.Messages);
        Assert.Equal(0, context.Repository.SaveChangesCalls);
    }

    [Fact]
    public async Task DeliverAsync_FileLargerThanLimit_SendsLinkWithoutDocument()
    {
        var context = new DeliveryContext(new ReportOptions { BotMaxFileBytes = 10 });
        var job = CreateSucceededJob();
        context.Repository.Jobs.Add(job);

        var outcome = await context.Service.DeliverAsync(job, new byte[11], CancellationToken.None);

        Assert.Equal(ReportDeliveryOutcome.DeliveredLink, outcome);
        Assert.Empty(context.Messenger.Documents);
        var message = Assert.Single(context.Messenger.Messages);
        Assert.Contains($"https://storage.test/{ObjectKey}?ttl=300", message.Text);
        Assert.Equal(Now, job.DeliveredAt);
        Assert.Null(job.DeliveryError);
    }

    [Fact]
    public async Task DeliverAsync_DocumentAndLinkFail_RecordsDeliveryError()
    {
        var context = new DeliveryContext();
        var job = CreateSucceededJob();
        context.Repository.Jobs.Add(job);
        context.Messenger.DocumentException = new TelegramApiException("Telegram API request failed.", 500);
        context.Messenger.MessageException = new TelegramApiException("Telegram API request failed.", 502);

        var outcome = await context.Service.DeliverAsync(job, new byte[] { 1, 2 }, CancellationToken.None);

        Assert.Equal(ReportDeliveryOutcome.Failed, outcome);
        Assert.Empty(context.Messenger.Documents);
        Assert.Empty(context.Messenger.Messages);
        Assert.Null(job.DeliveredAt);
        Assert.Equal(ReportDeliveryService.DeliveryFailureMessage, job.DeliveryError);
        Assert.Equal(1, context.Repository.SaveChangesCalls);
    }

    [Fact]
    public async Task DeliverAsync_NotSucceededOrWithoutChat_ReturnsSkipped()
    {
        var context = new DeliveryContext();
        var queued = ReportJob.Create(
            ReportJob.SummaryType,
            null,
            From,
            To,
            Guid.NewGuid(),
            ChatId,
            Now, workspaceId: WorkspaceId);
        var withoutChat = CreateSucceededJob(notifyChatId: null);

        var queuedOutcome = await context.Service.DeliverAsync(queued, new byte[] { 1 }, CancellationToken.None);
        var withoutChatOutcome = await context.Service.DeliverAsync(withoutChat, new byte[] { 1 }, CancellationToken.None);

        Assert.Equal(ReportDeliveryOutcome.Skipped, queuedOutcome);
        Assert.Equal(ReportDeliveryOutcome.Skipped, withoutChatOutcome);
        Assert.Empty(context.Messenger.Messages);
        Assert.Empty(context.Messenger.Documents);
        Assert.Empty(context.Storage.PresignedRequests);
        Assert.Equal(0, context.Repository.SaveChangesCalls);
        Assert.Null(queued.DeliveredAt);
        Assert.Null(withoutChat.DeliveredAt);
    }

    private static ReportJob CreateSucceededJob(long? notifyChatId = ChatId)
    {
        var job = ReportJob.Create(
            ReportJob.SummaryType,
            null,
            From,
            To,
            Guid.NewGuid(),
            notifyChatId,
            Now, workspaceId: WorkspaceId);
        job.Start(Now);
        job.Complete(ObjectKey, FileName, 4, Now.AddDays(30), Now);
        return job;
    }

    private sealed class DeliveryContext(ReportOptions? options = null)
    {
        public FakeReportJobRepository Repository { get; } = new();

        public FakeFileStorage Storage { get; } = new();

        public FakeTelegramMessenger Messenger { get; } = new();

        public ReportDeliveryService Service => new(
            Repository,
            Storage,
            Messenger,
            options ?? new ReportOptions(),
            new FixedTimeProvider(Now));
    }
}
