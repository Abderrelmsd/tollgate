using FluentValidation;
using Portal;
using Tollgate.SampleApi;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddPortal(o =>
{
    o.Title = "Tollgate Sample API";
    o.Description = "The product being sold in the Tollgate demo: a small text-analysis API. " +
                    "Version 1 is deprecated; version 2 adds sentence counts and language-neutral reading time.";
    o.Versions = [1, 2];
    o.Deprecated[1] = new VersionDeprecation
    {
        Sunset = new DateTimeOffset(2027, 12, 31, 0, 0, 0, TimeSpan.Zero),
        Link = "https://github.com/Abderrelmsd/Tollgate#sample-api-versions",
    };
});
builder.Services.AddPortalValidators(typeof(Program).Assembly);
builder.Services.AddSingleton(TimeProvider.System);

var app = builder.Build();

app.UsePortal();

app.MapGet("/health", () => Results.Ok(new { status = "ok" }));

app.MapPortalApi(1, v1 =>
{
    v1.MapPost("/text/stats", (TextRequest request) => Results.Ok(TextAnalysis.V1(request.Text)))
      .WithName("TextStatsV1")
      .WithSummary("Count words and characters (deprecated, use v2).");
    v1.MapGet("/time", (TimeProvider clock) => Results.Ok(new TimeResponse(clock.GetUtcNow())))
      .WithName("TimeV1")
      .WithSummary("The current UTC time.");
});

app.MapPortalApi(2, v2 =>
{
    v2.MapPost("/text/stats", (TextRequest request) => Results.Ok(TextAnalysis.V2(request.Text)))
      .WithName("TextStatsV2")
      .WithSummary("Count words, characters and sentences, and estimate reading time.");
    v2.MapGet("/time", (TimeProvider clock) => Results.Ok(new TimeResponse(clock.GetUtcNow())))
      .WithName("TimeV2")
      .WithSummary("The current UTC time.");
    v2.MapGet("/words/{word}/length", (string word) =>
        string.IsNullOrWhiteSpace(word)
            ? throw new BadRequestException("A word is required.", "word-required")
            : Results.Ok(new WordLengthResponse(word, word.Length)))
      .WithName("WordLengthV2")
      .WithSummary("The length of one word. Cheap to serve, handy for demos.");
});

app.MapPortalOpenApi();

app.Run();

namespace Tollgate.SampleApi
{
    /// <summary>Marker so tests can host this API in-process with <c>WebApplicationFactory</c>.</summary>
    public sealed class SampleApiMarker;
}
