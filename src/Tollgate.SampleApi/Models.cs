using FluentValidation;

namespace Tollgate.SampleApi;

public sealed record TextRequest(string Text);

public sealed class TextRequestValidator : AbstractValidator<TextRequest>
{
    public const int MaxLength = 100_000;

    public TextRequestValidator()
    {
        RuleFor(r => r.Text)
            .NotEmpty().WithMessage("Text is required.")
            .MaximumLength(MaxLength).WithMessage($"Text can be at most {MaxLength:N0} characters.");
    }
}

public sealed record TextStatsV1(int Words, int Characters);

public sealed record TextStatsV2(int Words, int Characters, int Sentences, double ReadingTimeSeconds);

public sealed record TimeResponse(DateTimeOffset Utc);

public sealed record WordLengthResponse(string Word, int Length);

public static class TextAnalysis
{
    private const double WordsPerMinute = 230;

    public static int CountWords(string text) =>
        text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;

    public static int CountSentences(string text)
    {
        var count = 0;
        var inSentence = false;
        foreach (var c in text)
        {
            if (c is '.' or '!' or '?')
            {
                if (inSentence) count++;
                inSentence = false;
            }
            else if (!char.IsWhiteSpace(c))
            {
                inSentence = true;
            }
        }
        return inSentence ? count + 1 : count;
    }

    public static TextStatsV1 V1(string text) => new(CountWords(text), text.Length);

    public static TextStatsV2 V2(string text)
    {
        var words = CountWords(text);
        return new(words, text.Length, CountSentences(text), Math.Round(words / WordsPerMinute * 60, 1));
    }
}
