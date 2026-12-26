using System.Net;

namespace TightLines.Web.Tests;

[Collection(WebCollection.Name)]
public class HealthEndpointTests(TightLinesWebFactory factory)
{
    [Fact]
    public async Task Health_ReturnsOk_WhenDatabaseIsReachable()
    {
        var client = factory.CreateClient();

        var response = await client.GetAsync("/api/health");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("\"connected\"", body);
    }

    [Fact]
    public async Task UnknownApiRoute_Returns404ProblemDetails_NotSpaHtml()
    {
        var client = factory.CreateClient();

        var response = await client.GetAsync("/api/nonexistent");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Contains("\"status\":404", body);
        Assert.DoesNotContain("<html", body, StringComparison.OrdinalIgnoreCase);
    }
}
