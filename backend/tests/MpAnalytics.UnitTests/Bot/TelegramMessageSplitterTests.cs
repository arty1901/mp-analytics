using MpAnalytics.Core.Bot;

namespace MpAnalytics.UnitTests.Bot;

public sealed class TelegramMessageSplitterTests
{
    private static readonly string[] ExpectedWords = ["Абзац", "текста", "для", "проверки"];

    [Fact]
    public void Split_ShortEmptyAndMissingText_ReturnsSingleChunkOrNothing()
    {
        Assert.Empty(TelegramMessageSplitter.Split(null));
        Assert.Empty(TelegramMessageSplitter.Split(string.Empty));
        Assert.Equal(["Короткая сводка"], TelegramMessageSplitter.Split("Короткая сводка"));
        Assert.Equal(["a\nb"], TelegramMessageSplitter.Split("a\r\nb"));
    }

    [Fact]
    public void Split_LongText_PrefersParagraphBreaks()
    {
        var paragraphs = Enumerable.Repeat("Абзац текста для проверки", 8).ToArray();
        var text = string.Join("\n\n", paragraphs);

        var chunks = TelegramMessageSplitter.Split(text, maxLength: 60);

        Assert.True(chunks.Count > 1);
        Assert.All(chunks, chunk => Assert.InRange(chunk.Length, 1, 60));
        Assert.All(chunks, chunk =>
        {
            var words = chunk.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            Assert.All(words, word => Assert.Contains(word, ExpectedWords));
        });
        Assert.Equal(text, string.Join("\n\n", chunks));
    }

    [Fact]
    public void Split_LongText_PrefersLineBreaksWhenNoParagraphs()
    {
        var lines = Enumerable.Repeat("Строка отчёта", 20).ToArray();
        var text = string.Join("\n", lines);

        var chunks = TelegramMessageSplitter.Split(text, maxLength: 40);

        Assert.True(chunks.Count > 1);
        Assert.All(chunks, chunk =>
        {
            Assert.InRange(chunk.Length, 1, 40);
            Assert.All(
                chunk.Split('\n'),
                line => Assert.Equal("Строка отчёта", line));
        });
        Assert.Equal(text, string.Join("\n", chunks));
    }

    [Fact]
    public void Split_LongText_PrefersSpacesWhenNoLineBreaks()
    {
        var text = string.Join(" ", Enumerable.Repeat("слово", 20));

        var chunks = TelegramMessageSplitter.Split(text, maxLength: 25);

        Assert.True(chunks.Count > 1);
        Assert.All(chunks, chunk =>
        {
            Assert.InRange(chunk.Length, 1, 25);
            Assert.All(
                chunk.Split(' '),
                word => Assert.Equal("слово", word));
        });
        Assert.Equal(text, string.Join(" ", chunks));
    }

    [Fact]
    public void Split_LongToken_HardCutsIntoMaxLengthChunks()
    {
        var text = new string('a', 100);

        var chunks = TelegramMessageSplitter.Split(text, maxLength: 40);

        Assert.Equal([40, 40, 20], chunks.Select(chunk => chunk.Length));
        Assert.Equal(text, string.Concat(chunks));
    }

    [Fact]
    public void Split_ManyBreaks_NeverReturnsEmptyChunks()
    {
        var text = string.Join("\n\n\n", Enumerable.Repeat("x", 50));

        var chunks = TelegramMessageSplitter.Split(text, maxLength: 10);

        Assert.NotEmpty(chunks);
        Assert.All(chunks, chunk =>
        {
            Assert.False(string.IsNullOrWhiteSpace(chunk));
            Assert.True(chunk.Length <= 10);
        });
        Assert.Equal(new string('x', 50), string.Concat(chunks).Replace("\n", string.Empty, StringComparison.Ordinal));
    }

    [Fact]
    public void Split_NonPositiveMaxLength_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => TelegramMessageSplitter.Split("text", 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => TelegramMessageSplitter.Split("text", -5));
    }
}
