using MpAnalytics.Core.Ai;

namespace MpAnalytics.UnitTests.Ai;

public sealed class ReviewTextSanitizerTests
{
    [Fact]
    public void Sanitize_RemovesContactsLinksAndHandles()
    {
        var text =
            "Отличный товар! Пишите на user@example.com, звоните +7 (999) 123-45-67, "
            + "подробности на https://example.com/item и в @seller_name. Спасибо!";

        var result = ReviewTextSanitizer.Sanitize(text);

        Assert.DoesNotContain("user@example.com", result, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("999", result, StringComparison.Ordinal);
        Assert.DoesNotContain("https://", result, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("@seller_name", result, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Отличный товар!", result, StringComparison.Ordinal);
        Assert.Contains("Спасибо!", result, StringComparison.Ordinal);
        Assert.DoesNotContain("  ", result, StringComparison.Ordinal);
    }

    [Fact]
    public void Sanitize_RemovesCardAndLongNumbers()
    {
        const string text = "Оплата картой 4276 1234 5678 9012, паспорт 4509123456, заказ 12345678.";

        var result = ReviewTextSanitizer.Sanitize(text);

        Assert.DoesNotContain("4276", result, StringComparison.Ordinal);
        Assert.DoesNotContain("4509123456", result, StringComparison.Ordinal);
        Assert.DoesNotContain("12345678", result, StringComparison.Ordinal);
        Assert.Contains("Оплата картой", result, StringComparison.Ordinal);
    }

    [Fact]
    public void Sanitize_NormalizesWhitespaceAndTruncatesLongText()
    {
        var text = "   Очень   длинный\n\nотзыв\t" + new string('а', 500);

        var result = ReviewTextSanitizer.Sanitize(text);

        Assert.True(result.Length <= ReviewTextSanitizer.MaxLength);
        Assert.EndsWith("…", result, StringComparison.Ordinal);
        Assert.DoesNotContain("\n", result, StringComparison.Ordinal);
        Assert.DoesNotContain("\t", result, StringComparison.Ordinal);
        Assert.DoesNotContain("  ", result, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   \n\t ")]
    public void Sanitize_EmptyOrWhitespace_ReturnsEmpty(string? text)
    {
        Assert.Equal(string.Empty, ReviewTextSanitizer.Sanitize(text));
    }

    [Fact]
    public void Sanitize_PlainTextUnderLimit_IsPreserved()
    {
        const string text = "Кружка удобная, пришла без сколов.";

        Assert.Equal(text, ReviewTextSanitizer.Sanitize(text));
    }
}
