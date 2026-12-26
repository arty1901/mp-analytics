namespace MpAnalytics.IntegrationTests;

[CollectionDefinition("api")]
public sealed class ApiTestGroup : ICollectionFixture<ApiFactory>
{
    public const string Name = "api";
}
