using System.Security.Cryptography;
using Microsoft.Extensions.Options;
using MpAnalytics.Core.Accounts;
using MpAnalytics.Infrastructure.Security;

namespace MpAnalytics.UnitTests.Security;

public sealed class EnvelopeCredentialProtectorTests
{
    private static readonly Guid WorkspaceId = Guid.Parse("018f6b8e-2f5b-7c34-9c2e-2d3c4b5a6978");
    private static readonly Guid OtherWorkspaceId = Guid.Parse("018f6b8e-2f5b-7c34-9c2e-2d3c4b5a6979");
    private static readonly Guid AccountId = Guid.Parse("018f6b8e-2f5b-7c34-9c2e-2d3c4b5a6980");
    private static readonly Guid OtherAccountId = Guid.Parse("018f6b8e-2f5b-7c34-9c2e-2d3c4b5a6981");

    [Fact]
    public void Protect_ThenTryUnprotect_RoundTripsWithV2Envelope()
    {
        var protector = CreateProtector(("primary", Key1));

        var envelope = protector.Protect(
            WorkspaceId,
            AccountId,
            Marketplace.Wb,
            "wb-token-secret");

        Assert.Equal(2, envelope.CipherVersion);
        Assert.Equal("primary", envelope.KeyId);
        Assert.NotEmpty(envelope.WrappedDek);
        Assert.NotEmpty(envelope.Ciphertext);
        Assert.DoesNotContain(
            "wb-token-secret",
            Convert.ToBase64String(envelope.Ciphertext),
            StringComparison.Ordinal);
        Assert.True(protector.TryUnprotect(
            WorkspaceId,
            AccountId,
            Marketplace.Wb,
            envelope,
            out var plaintext));
        Assert.Equal("wb-token-secret", plaintext);
    }

    [Fact]
    public void Protect_SamePlaintext_ProducesUniqueDekAndCiphertext()
    {
        var protector = CreateProtector(("primary", Key1));

        var first = protector.Protect(WorkspaceId, AccountId, Marketplace.Ozon, "same-secret");
        var second = protector.Protect(WorkspaceId, AccountId, Marketplace.Ozon, "same-secret");

        Assert.NotEqual(first.WrappedDek, second.WrappedDek);
        Assert.NotEqual(first.Ciphertext, second.Ciphertext);
    }

    [Fact]
    public void TryUnprotect_DifferentWorkspaceAccountOrMarketplace_ReturnsFalse()
    {
        var protector = CreateProtector(("primary", Key1));
        var envelope = protector.Protect(WorkspaceId, AccountId, Marketplace.Wb, "secret");

        Assert.False(protector.TryUnprotect(
            OtherWorkspaceId,
            AccountId,
            Marketplace.Wb,
            envelope,
            out var workspacePlaintext));
        Assert.Equal(string.Empty, workspacePlaintext);
        Assert.False(protector.TryUnprotect(
            WorkspaceId,
            OtherAccountId,
            Marketplace.Wb,
            envelope,
            out _));
        Assert.False(protector.TryUnprotect(
            WorkspaceId,
            AccountId,
            Marketplace.Ozon,
            envelope,
            out _));
    }

    [Fact]
    public void TryUnprotect_TamperedCiphertextOrWrappedDek_ReturnsFalse()
    {
        var protector = CreateProtector(("primary", Key1));
        var envelope = protector.Protect(WorkspaceId, AccountId, Marketplace.Wb, "secret");

        var tamperedCiphertext = envelope.Ciphertext.ToArray();
        tamperedCiphertext[^1] ^= 0xFF;
        Assert.False(protector.TryUnprotect(
            WorkspaceId,
            AccountId,
            Marketplace.Wb,
            envelope with { Ciphertext = tamperedCiphertext },
            out _));

        var tamperedWrappedDek = envelope.WrappedDek.ToArray();
        tamperedWrappedDek[0] ^= 0xFF;
        Assert.False(protector.TryUnprotect(
            WorkspaceId,
            AccountId,
            Marketplace.Wb,
            envelope with { WrappedDek = tamperedWrappedDek },
            out _));
    }

    [Fact]
    public void TryUnprotect_UnknownKeyId_ReturnsFalse()
    {
        var protector = CreateProtector(("primary", Key1));
        var envelope = protector.Protect(WorkspaceId, AccountId, Marketplace.Wb, "secret");

        Assert.False(protector.TryUnprotect(
            WorkspaceId,
            AccountId,
            Marketplace.Wb,
            envelope with { KeyId = "unknown" },
            out _));
        Assert.False(protector.TryUnprotect(
            WorkspaceId,
            AccountId,
            Marketplace.Wb,
            envelope with { CipherVersion = 1 },
            out _));
    }

    [Fact]
    public void Rewrap_ChangesKeyId_KeepsCiphertext_AndDecryptsUnderNewKey()
    {
        var singleKeyProtector = CreateProtector(("kek-1", Key1));
        var envelope = singleKeyProtector.Protect(
            WorkspaceId,
            AccountId,
            Marketplace.Ozon,
            "ozon-secret");
        var rotatedProtector = CreateProtector(("kek-2", Key2), ("kek-1", Key1));

        var rewrapped = rotatedProtector.Rewrap(
            WorkspaceId,
            AccountId,
            Marketplace.Ozon,
            envelope);

        Assert.Equal("kek-2", rewrapped.KeyId);
        Assert.Equal(envelope.Ciphertext, rewrapped.Ciphertext);
        Assert.NotEqual(envelope.WrappedDek, rewrapped.WrappedDek);
        Assert.True(rotatedProtector.TryUnprotect(
            WorkspaceId,
            AccountId,
            Marketplace.Ozon,
            rewrapped,
            out var plaintext));
        Assert.Equal("ozon-secret", plaintext);

        var newKeyOnly = CreateProtector(("kek-2", Key2));
        Assert.True(newKeyOnly.TryUnprotect(
            WorkspaceId,
            AccountId,
            Marketplace.Ozon,
            rewrapped,
            out _));
        Assert.False(newKeyOnly.TryUnprotect(
            WorkspaceId,
            AccountId,
            Marketplace.Ozon,
            envelope,
            out _));
    }

    [Fact]
    public void Rewrap_WithWrongWorkspaceOrAccount_ThrowsCryptographicException()
    {
        var protector = CreateProtector(("kek-1", Key1), ("kek-2", Key2));
        var envelope = protector.Protect(WorkspaceId, AccountId, Marketplace.Wb, "secret");

        Assert.Throws<CryptographicException>(() => protector.Rewrap(
            OtherWorkspaceId,
            AccountId,
            Marketplace.Wb,
            envelope));
        Assert.Throws<CryptographicException>(() => protector.Rewrap(
            WorkspaceId,
            OtherAccountId,
            Marketplace.Wb,
            envelope));
    }

    [Fact]
    public void TryUnprotectLegacy_AcceptsV1CiphertextEncryptedWithConfiguredKey()
    {
        var legacy = new AesGcmSecretProtector(
            Options.Create(new SecurityOptions { TokenEncryptionKey = Key1 }));
        var legacyCiphertext = legacy.Protect("""{"token":"legacy-token"}""");
        var protector = CreateProtector(("kek-2", Key2), ("kek-1", Key1));

        Assert.True(protector.TryUnprotectLegacy(legacyCiphertext, out var plaintext));
        Assert.Equal("""{"token":"legacy-token"}""", plaintext);

        var wrongProtector = CreateProtector(("kek-2", Key2));
        Assert.False(wrongProtector.TryUnprotectLegacy(legacyCiphertext, out var empty));
        Assert.Equal(string.Empty, empty);
    }

    [Fact]
    public void TryUnprotectLegacy_RejectsV2AndGarbage()
    {
        var protector = CreateProtector(("primary", Key1));

        Assert.False(protector.TryUnprotectLegacy("v2.AAAA", out _));
        Assert.False(protector.TryUnprotectLegacy("garbage", out _));
        Assert.False(protector.TryUnprotectLegacy(string.Empty, out _));
    }

    private static EnvelopeCredentialProtector CreateProtector(params (string Id, string Key)[] keys)
    {
        var provider = new StaticKeyProvider(keys[0].Id, keys.ToDictionary(
            key => key.Id,
            key => Convert.FromBase64String(key.Key),
            StringComparer.Ordinal));
        return new EnvelopeCredentialProtector(provider);
    }

    private sealed class StaticKeyProvider(
        string activeKeyId,
        IReadOnlyDictionary<string, byte[]> keys) : IKeyEncryptionKeyProvider
    {
        public string ActiveKeyId => activeKeyId;

        public IReadOnlyCollection<string> KeyIds => keys.Keys.ToList();

        public bool TryGetKey(string keyId, out ReadOnlyMemory<byte> key)
        {
            if (keys.TryGetValue(keyId, out var value))
            {
                key = value;
                return true;
            }

            key = ReadOnlyMemory<byte>.Empty;
            return false;
        }
    }

    private static string Key1 => AesGcmSecretProtectorTests.ValidKey;

    private static string Key2 => Convert.ToBase64String(
        Enumerable.Range(101, 32).Select(i => (byte)i).ToArray());
}
