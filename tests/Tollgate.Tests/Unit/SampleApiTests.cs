using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Tollgate.SampleApi;

namespace Tollgate.Tests.Unit;

/// <summary>The sample API exercised in-process: no sockets, no database.</summary>
public class SampleApiTests(WebApplicationFactory<SampleApiMarker> factory) : IClassFixture<WebApplicationFactory<SampleApiMarker>>
{
    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task V2_text_stats_counts_words_and_sentences()
    {
        var response = await _client.PostAsJsonAsync("/v2/text/stats", new { text = "Hello there. How are you? Fine!" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(6, body.GetProperty("words").GetInt32());
        Assert.Equal(3, body.GetProperty("sentences").GetInt32());
    }

    [Fact]
    public async Task V1_still_works_but_announces_its_sunset()
    {
        var response = await _client.PostAsJsonAsync("/v1/text/stats", new { text = "a b c" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.Contains("Deprecation"), "v1 should carry a Deprecation header");
        Assert.True(response.Headers.Contains("Sunset"), "v1 should carry a Sunset header");
    }

    [Fact]
    public async Task V2_is_not_marked_deprecated()
    {
        var response = await _client.GetAsync("/v2/time");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.False(response.Headers.Contains("Deprecation"));
        Assert.True(response.Headers.Contains("api-supported-versions"));
    }

    [Fact]
    public async Task Invalid_input_returns_a_problem_document_with_field_errors()
    {
        var response = await _client.PostAsJsonAsync("/v2/text/stats", new { text = "" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(body.TryGetProperty("errors", out var errors));
        Assert.Equal(JsonValueKind.Object, errors.ValueKind);
    }

    [Fact]
    public async Task An_unknown_version_is_refused_with_the_versions_that_exist()
    {
        var response = await _client.GetAsync("/v9/time");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("unsupported-api-version", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Unexpected_routes_get_the_same_problem_shape_not_a_blank_404()
    {
        var response = await _client.GetAsync("/v2/nope");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task Each_version_publishes_its_own_openapi_document(int version)
    {
        var response = await _client.GetAsync($"/openapi/v{version}.json");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var doc = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Contains($"/v{version}/text/stats", doc.GetProperty("paths").EnumerateObject().Select(p => p.Name));
    }

    [Fact]
    public async Task The_health_check_is_not_versioned()
    {
        var response = await _client.GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
