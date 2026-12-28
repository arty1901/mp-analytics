using MpAnalytics.Core.Auth;

namespace MpAnalytics.UnitTests.Auth;

public sealed class TelegramInitDataValidatorTests
{
    private static readonly TimeSpan MaxAge = TimeSpan.FromHours(24);

    [Fact]
    public void Validate_ValidInitDataWithoutSignature_ReturnsUserAndMetadata()
    {
        var result = Validate(InitDataFixtures.ValidWithoutSignature);

        Assert.True(result.IsValid);
        Assert.Equal(InitDataValidationError.None, result.Error);
        var user = Assert.IsType<TelegramUser>(result.User);
        Assert.Equal(279058397, user.Id);
        Assert.Equal("vdkfrost", user.Username);
        Assert.Equal("Владислав", user.FirstName);
        Assert.Equal("Кибенко", user.LastName);
        Assert.Equal("AAHdF6IQAAAAAN0XohDhrOrc", result.QueryId);
        Assert.Equal<DateTimeOffset?>(InitDataFixtures.AuthDate, result.AuthDate);
    }

    [Fact]
    public void Validate_ValidInitDataWithSignature_IncludesSignatureInDataCheckString()
    {
        var result = Validate(InitDataFixtures.ValidWithSignature);

        Assert.True(result.IsValid);
        Assert.Equal(InitDataValidationError.None, result.Error);
    }

    [Fact]
    public void Validate_HashComputedWithoutSignature_ReturnsInvalidHash()
    {
        var result = Validate(InitDataFixtures.HashExcludingSignature);

        Assert.False(result.IsValid);
        Assert.Equal(InitDataValidationError.InvalidHash, result.Error);
    }

    [Fact]
    public void Validate_TamperedUser_ReturnsInvalidHash()
    {
        var result = Validate(InitDataFixtures.TamperedUserOriginalHash);

        Assert.False(result.IsValid);
        Assert.Equal(InitDataValidationError.InvalidHash, result.Error);
    }

    [Fact]
    public void Validate_WrongBotToken_ReturnsInvalidHash()
    {
        var result = TelegramInitDataValidator.Validate(
            InitDataFixtures.ValidWithoutSignature,
            "123456789:WRONG_token_for_initData_fixtures_only",
            MaxAge,
            InitDataFixtures.Now);

        Assert.False(result.IsValid);
        Assert.Equal(InitDataValidationError.InvalidHash, result.Error);
    }

    [Fact]
    public void Validate_AuthDateAtMaxAgeBoundary_IsValid()
    {
        var result = TelegramInitDataValidator.Validate(
            InitDataFixtures.ValidWithoutSignature,
            InitDataFixtures.BotToken,
            MaxAge,
            InitDataFixtures.AuthDate.AddHours(24));

        Assert.True(result.IsValid);
    }

    [Fact]
    public void Validate_AuthDateOlderThanMaxAge_ReturnsAuthDateExpired()
    {
        var result = TelegramInitDataValidator.Validate(
            InitDataFixtures.ValidWithoutSignature,
            InitDataFixtures.BotToken,
            MaxAge,
            InitDataFixtures.AuthDate.AddHours(24).AddSeconds(1));

        Assert.False(result.IsValid);
        Assert.Equal(InitDataValidationError.AuthDateExpired, result.Error);
    }

    [Fact]
    public void Validate_AuthDateInFutureWithinSkew_IsValid()
    {
        var result = TelegramInitDataValidator.Validate(
            InitDataFixtures.ValidWithoutSignature,
            InitDataFixtures.BotToken,
            MaxAge,
            InitDataFixtures.AuthDate.Subtract(TelegramInitDataValidator.MaxFutureSkew));

        Assert.True(result.IsValid);
    }

    [Fact]
    public void Validate_AuthDateInFutureBeyondSkew_ReturnsAuthDateInFuture()
    {
        var result = TelegramInitDataValidator.Validate(
            InitDataFixtures.ValidWithoutSignature,
            InitDataFixtures.BotToken,
            MaxAge,
            InitDataFixtures.AuthDate.Subtract(TelegramInitDataValidator.MaxFutureSkew).AddSeconds(-1));

        Assert.False(result.IsValid);
        Assert.Equal(InitDataValidationError.AuthDateInFuture, result.Error);
    }

    [Fact]
    public void Validate_MissingHash_ReturnsMissingHash()
    {
        var result = Validate(InitDataFixtures.WithoutHash);

        Assert.False(result.IsValid);
        Assert.Equal(InitDataValidationError.MissingHash, result.Error);
    }

    [Fact]
    public void Validate_MalformedHash_ReturnsInvalidHash()
    {
        var result = Validate(InitDataFixtures.MalformedHash);

        Assert.False(result.IsValid);
        Assert.Equal(InitDataValidationError.InvalidHash, result.Error);
    }

    [Fact]
    public void Validate_UppercaseHash_IsValid()
    {
        var result = Validate(InitDataFixtures.UppercaseHash);

        Assert.True(result.IsValid);
    }

    [Fact]
    public void Validate_MissingAuthDate_ReturnsMissingAuthDate()
    {
        var result = Validate(InitDataFixtures.MissingAuthDate);

        Assert.False(result.IsValid);
        Assert.Equal(InitDataValidationError.MissingAuthDate, result.Error);
    }

    [Fact]
    public void Validate_NonNumericAuthDate_ReturnsMalformed()
    {
        var result = Validate(InitDataFixtures.MalformedAuthDate);

        Assert.False(result.IsValid);
        Assert.Equal(InitDataValidationError.Malformed, result.Error);
    }

    [Fact]
    public void Validate_MissingUser_ReturnsMissingUser()
    {
        var result = Validate(InitDataFixtures.MissingUser);

        Assert.False(result.IsValid);
        Assert.Equal(InitDataValidationError.MissingUser, result.Error);
    }

    [Fact]
    public void Validate_InvalidUserJson_ReturnsInvalidUser()
    {
        var result = Validate(InitDataFixtures.InvalidUserJson);

        Assert.False(result.IsValid);
        Assert.Equal(InitDataValidationError.InvalidUser, result.Error);
    }

    [Fact]
    public void Validate_NonPositiveUserId_ReturnsInvalidUser()
    {
        var result = Validate(InitDataFixtures.InvalidUserId);

        Assert.False(result.IsValid);
        Assert.Equal(InitDataValidationError.InvalidUser, result.Error);
    }

    [Fact]
    public void Validate_PlusEncodedSpaceInUser_DecodesToSpace()
    {
        var result = Validate(InitDataFixtures.PlusSpaceUser);

        Assert.True(result.IsValid);
        var user = Assert.IsType<TelegramUser>(result.User);
        Assert.Equal(123456789, user.Id);
        Assert.Equal("Ivan Petrov", user.FirstName);
        Assert.Equal("plus_user", user.Username);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Validate_EmptyInitData_ReturnsEmptyInitData(string? initData)
    {
        var result = Validate(initData);

        Assert.False(result.IsValid);
        Assert.Equal(InitDataValidationError.EmptyInitData, result.Error);
    }

    [Theory]
    [InlineData("broken")]
    [InlineData("a=b&broken")]
    [InlineData("=value")]
    [InlineData("a=b&&c=d")]
    public void Validate_MalformedQueryString_ReturnsMalformed(string initData)
    {
        var result = Validate(initData);

        Assert.False(result.IsValid);
        Assert.Equal(InitDataValidationError.Malformed, result.Error);
    }

    [Fact]
    public void Validate_TooLongInitData_ReturnsMalformed()
    {
        var result = Validate($"{InitDataFixtures.ValidWithoutSignature}&pad={new string('a', 20_000)}");

        Assert.False(result.IsValid);
        Assert.Equal(InitDataValidationError.Malformed, result.Error);
    }

    [Fact]
    public void Validate_DuplicateField_ReturnsMalformed()
    {
        var result = Validate(InitDataFixtures.DuplicateKey);

        Assert.False(result.IsValid);
        Assert.Equal(InitDataValidationError.Malformed, result.Error);
    }

    private static InitDataValidationResult Validate(string? initData)
        => TelegramInitDataValidator.Validate(
            initData,
            InitDataFixtures.BotToken,
            MaxAge,
            InitDataFixtures.Now);
}
