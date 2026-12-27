using Microsoft.Extensions.Options;
using MpAnalytics.Core.Accounts;
using MpAnalytics.Infrastructure.Security;

namespace MpAnalytics.UnitTests.Security;

public sealed class AesGcmSecretProtectorTests
{
    internal static readonly string ValidKey = Convert.ToBase64String(
        Enumerable.Range(1, 32).Select(i => (byte)i).ToArray());

    private static readonly string OtherValidKey = Convert.ToBase64String(
        Enumerable.Range(101, 32).Select(i => (byte)i).ToArray());

    [Fact]
    public void Protect_ThenTryUnprotect_RoundTrips()
    {
        var protector = CreateProtector(ValidKey);

        var protectedValue = protector.Protect("wb-secret-token-123");

        Assert.StartsWith("v1.", protectedValue, StringComparison.Ordinal);
        Assert.DoesNotContain("wb-secret-token-123", protectedValue, StringComparison.Ordinal);
        Assert.True(protector.TryUnprotect(protectedValue, out var plaintext));
        Assert.Equal("wb-secret-token-123", plaintext);
    }

    [Fact]
    public void Protect_SamePlaintext_ProducesDifferentCiphertexts()
    {
        var protector = CreateProtector(ValidKey);

        var first = protector.Protect("same-secret");
        var second = protector.Protect("same-secret");

        Assert.NotEqual(first, second);
    }

    [Fact]
    public void TryUnprotect_TamperedCiphertext_ReturnsFalse()
    {
        var protector = CreateProtector(ValidKey);
        var protectedValue = protector.Protect("secret");
        var payload = protectedValue["v1.".Length..];
        var tamperedPayload = payload[..^2] + (payload[^2] == 'A' ? 'B' : 'A') + payload[^1];

        Assert.False(protector.TryUnprotect("v1." + tamperedPayload, out var plaintext));
        Assert.Equal(string.Empty, plaintext);
    }

    [Fact]
    public void TryUnprotect_DifferentKey_ReturnsFalse()
    {
        var protectedValue = CreateProtector(ValidKey).Protect("secret");
        var otherProtector = CreateProtector(OtherValidKey);

        Assert.False(otherProtector.TryUnprotect(protectedValue, out _));
    }

    [Theory]
    [InlineData("")]
    [InlineData("garbage")]
    [InlineData("v1.")]
    [InlineData("v1.not-base64!")]
    [InlineData("v2.AAAA")]
    public void TryUnprotect_MalformedValue_ReturnsFalse(string value)
    {
        var protector = CreateProtector(ValidKey);

        Assert.False(protector.TryUnprotect(value, out var plaintext));
        Assert.Equal(string.Empty, plaintext);
    }

    [Fact]
    public void TryUnprotect_TooShortPayload_ReturnsFalse()
    {
        var protector = CreateProtector(ValidKey);
        var tooShort = "v1." + Convert.ToBase64String(new byte[10]);

        Assert.False(protector.TryUnprotect(tooShort, out _));
    }

    [Theory]
    [InlineData("")]
    [InlineData("not-base64!")]
    [InlineData("AAAA")]
    public void Constructor_InvalidKey_Throws(string key)
    {
        Assert.Throws<InvalidOperationException>(() => CreateProtector(key));
    }

    [Fact]
    public void IsValidKey_AcceptsOnlyBase64Of32Bytes()
    {
        Assert.True(AesGcmSecretProtector.IsValidKey(ValidKey));
        Assert.False(AesGcmSecretProtector.IsValidKey(""));
        Assert.False(AesGcmSecretProtector.IsValidKey("not-base64!"));
        Assert.False(AesGcmSecretProtector.IsValidKey(Convert.ToBase64String(new byte[16])));
        Assert.False(AesGcmSecretProtector.IsValidKey(null));
    }

    private static AesGcmSecretProtector CreateProtector(string key)
        => new(Options.Create(new SecurityOptions { TokenEncryptionKey = key }));
}
