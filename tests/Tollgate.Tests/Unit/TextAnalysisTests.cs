using Tollgate.SampleApi;

namespace Tollgate.Tests.Unit;

public class TextAnalysisTests
{
    [Theory]
    [InlineData("", 0)]
    [InlineData("   ", 0)]
    [InlineData("one", 1)]
    [InlineData("  two   words\n", 2)]
    public void Words_are_split_on_any_whitespace(string text, int words) =>
        Assert.Equal(words, TextAnalysis.CountWords(text));

    [Theory]
    [InlineData("", 0)]
    [InlineData("Hello.", 1)]
    [InlineData("Hello there. How are you? Fine!", 3)]
    [InlineData("No final stop", 1)]
    [InlineData("Wait... what?", 2)]
    public void Sentences_end_at_terminal_punctuation(string text, int sentences) =>
        Assert.Equal(sentences, TextAnalysis.CountSentences(text));

    [Fact]
    public void V2_adds_sentences_and_reading_time_to_v1()
    {
        var v1 = TextAnalysis.V1("a b c");
        var v2 = TextAnalysis.V2("a b c");
        Assert.Equal(v1.Words, v2.Words);
        Assert.Equal(v1.Characters, v2.Characters);
        Assert.Equal(1, v2.Sentences);
        Assert.True(v2.ReadingTimeSeconds > 0);
    }
}
